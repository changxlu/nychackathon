"""Program director grid, insurer report and curriculum progress: data only.

No pages here. These functions turn scored sessions into plain data and file
exports (JSON or Markdown) that a dashboard can show later.

    python -m edu.reports grid --sessions DIR [--sessions DIR ...]
    python -m edu.reports insurer --sessions DIR --format md --out report.md
    python -m edu.reports progress --sessions DIR --curriculum laparoscopic_fundamentals
    python -m edu.reports liability --sessions DIR --format md      (an estimate, see liability.py)

Rules it keeps (AGENTS.md 2.6, 4.14): every figure is counted from scorer
output; practice and assessed attempts are never mixed; the level is labeled
simulated; a requirement with no source is listed without a "met" line; and
nothing here says a learner is certified or cleared.

Attempt order: telemetry carries no wall-clock time, so attempts are ordered
by session ID as text. The simulator names sessions by start time
(`s_YYYYMMDD_HHMMSS`), which makes that order chronological for real sessions.
"Consecutive passes" is the longest run of passes anywhere in that order.
"""
from __future__ import annotations

import argparse
import json
import re
import statistics
import sys
from pathlib import Path

from edu.scorer import ScoringError, entrustment_level, load_rubric, load_task, score_file

REPO = Path(__file__).resolve().parents[2]
CURRICULA = REPO / "edu" / "data" / "curricula"
NOTICE = ("Record of simulated training. Not an official assessment. Each figure is computed from the recorded "
          "session files by the scorer; targets and rules name their published sources below.")
PLAIN_ID = re.compile(r"[a-z0-9_]{1,64}")


def collect(session_dirs, contracts_dir=None, assets_dir=None, rubrics_dir=None, overlay_dirs=()) -> dict:
    """Score every session found. Returns {"attempts": [...], "unscored": [...]}.

    One recording counts once: a second file with a session ID already seen is
    listed under `unscored` and not counted, whichever folder or name it has.
    The overlay log (assists and quiz) is looked for beside the recording, then
    in `overlay_dirs`.
    A recording whose header has no usable learner ID is listed there too.
    """
    attempts, unscored, seen = [], [], {}
    for folder in session_dirs:
        folder = Path(folder)
        if not folder.is_dir():
            raise ScoringError(f"session folder {folder} does not exist")
        for path in sorted(folder.glob("*.jsonl")):
            if path.name.endswith(".overlay.jsonl") or path.is_symlink() or not path.is_file():
                continue
            overlay = next((c for c in [path.with_name(path.stem + ".overlay.jsonl")] +
                            [Path(d) / f"{path.stem}.overlay.jsonl" for d in overlay_dirs] if c.is_file()),
                           path.with_name(path.stem + ".overlay.jsonl"))
            try:
                with open(path, encoding="utf-8") as fh:
                    header = json.loads(fh.readline())
                score = score_file(path, contracts_dir=contracts_dir, assets_dir=assets_dir, rubrics_dir=rubrics_dir,
                                   overlay_log_path=overlay if overlay.is_file() else None)
                user_id, session_id = header.get("user_id"), score["session_id"]
                if not isinstance(session_id, str) or not session_id:
                    raise ScoringError("header has no text session_id")
                if not isinstance(user_id, str) or not user_id.strip():
                    raise ScoringError("header has no text user_id, so the attempt belongs to no learner")
                if session_id in seen:
                    raise ScoringError(f"same session_id as {seen[session_id]}; counted once")
            except Exception as err:  # listed, never hidden and never fatal
                unscored.append({"file": path.name, "reason": str(err) or type(err).__name__})
                continue
            seen[session_id] = path.name
            attempts.append({"session_id": session_id, "user_id": user_id,
                             "task_id": score["task_id"], "mode": score["mode"], "pass": score["pass"],
                             "metrics": score["metrics"], "assists": score["assists"], "flags": score["flags"],
                             "complete": not any(f in ("no_task_start", "no_task_end") or f.startswith("missing_step:")
                                                 for f in score["flags"])})
    attempts.sort(key=lambda a: a["session_id"])
    return {"attempts": attempts, "unscored": unscored}


def _cell(attempts: list) -> dict:
    """Summary of one learner's attempts at one task in one mode. Times are
    taken from completed attempts only (started, ended, every step done)."""
    judged = [a["pass"] for a in attempts if a["pass"] is not None]
    times = [a["metrics"]["time_s"] for a in attempts if a.get("complete", True) and "time_s" in a["metrics"]]
    return {
        "attempts": len(attempts),
        "completed": sum(1 for a in attempts if a.get("complete", True)),
        "passes": sum(1 for p in judged if p),
        "no_verdict": len(attempts) - len(judged),
        "simulated_level": entrustment_level(judged),
        "best_time_s": min(times) if times else None,
        "median_time_s": round(statistics.median(times), 3) if times else None,
        "assists": sum(a["assists"] for a in attempts),
        "attempts_with_help_flag": sum(1 for a in attempts if "hint_or_quiz_in_assessed_mode" in a["flags"]),
        "sessions": [a["session_id"] for a in attempts],
    }


def program_grid(attempts: list, unscored=()) -> dict:
    """Learners by task. Each cell has `assessed` and `practice`, kept apart."""
    learners = sorted({a["user_id"] for a in attempts if a["user_id"]})
    tasks = sorted({a["task_id"] for a in attempts})
    cells = {}
    for learner in learners:
        cells[learner] = {}
        for task in tasks:
            mine = [a for a in attempts if a["user_id"] == learner and a["task_id"] == task]
            cells[learner][task] = {mode: _cell([a for a in mine if a["mode"] == mode])
                                    for mode in ("assessed", "practice")}
    return {"notice": NOTICE, "level_label": "Simulated entrustment level (1 to 4), from the pass rate on one task",
            "learners": learners, "tasks": tasks, "cells": cells, "attempts_not_scored": list(unscored)}


def load_curriculum(curriculum_id: str, folder=CURRICULA, _seen=()) -> dict:
    """Read a curriculum. `extends` names a base program; the site's own
    requirements replace the base's for the same task and mode."""
    if not PLAIN_ID.fullmatch(str(curriculum_id)) or curriculum_id in _seen:
        raise ScoringError(f"curriculum {curriculum_id!r}: not a curriculum ID, or it extends itself")
    path = Path(folder) / f"{curriculum_id}.json"
    if not path.is_file():
        raise ScoringError(f"no curriculum at {path}")
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError) as err:
        raise ScoringError(f"curriculum {path}: cannot be read ({err})") from None
    if not isinstance(data, dict) or data.get("schema_version") != 1 or not isinstance(data.get("requirements"), list):
        raise ScoringError(f"curriculum {path}: expected schema_version 1 and a 'requirements' list")
    for req in data["requirements"]:
        passes = req.get("consecutive_passes") if isinstance(req, dict) else 0
        if (not isinstance(req, dict) or not PLAIN_ID.fullmatch(str(req.get("task_id")))
                or req.get("mode") not in ("assessed", "practice")
                or not (passes is None or (type(passes) is int and passes > 0))):
            raise ScoringError(f"curriculum {path}: each requirement needs task_id, mode, and consecutive_passes (a count or null)")
    if data.get("id") != curriculum_id:
        raise ScoringError(f"curriculum {path}: 'id' must be {curriculum_id!r}, the file's name")
    if data.get("extends"):
        base = load_curriculum(data["extends"], folder, (*_seen, curriculum_id))
        own = {(r["task_id"], r["mode"]): r for r in data["requirements"]}
        merged = [own.pop((r["task_id"], r["mode"]), r) for r in base["requirements"]] + list(own.values())
        data = {**base, **data, "requirements": merged, "base": base["id"]}
    return data


def curriculum_progress(curriculum: dict, attempts: list, unscored=()) -> dict:
    """Per learner: where they stand on each requirement of a curriculum."""
    learners = sorted({a["user_id"] for a in attempts if a["user_id"]})
    out = {"notice": NOTICE, "curriculum": curriculum["id"], "title": curriculum.get("title"),
           "framework_reference": curriculum.get("framework_reference"), "learners": {},
           "attempts_not_scored": list(unscored)}
    for learner in learners:
        rows = []
        for req in curriculum["requirements"]:
            mine = [a for a in attempts if a["user_id"] == learner and a["task_id"] == req["task_id"]
                    and a["mode"] == req["mode"]]
            run = best = 0
            for attempt in mine:  # ordered by session ID
                run = run + 1 if attempt["pass"] is True else 0
                best = max(best, run)
            source = req.get("source") if isinstance(req.get("source"), str) and req["source"].strip() else None
            needed = req.get("consecutive_passes") if source else None
            rows.append({"task_id": req["task_id"], "mode": req["mode"], "attempts": len(mine),
                         "longest_run_of_passes": best, "required_consecutive_passes": needed,
                         "met": None if needed is None else best >= needed, "source": source})
        out["learners"][learner] = rows
    return out


def insurer_report(attempts: list, unscored: list, contracts_dir=None, rubrics_dir=None) -> dict:
    """What a program could hand an insurer: assessed attempts only, with the
    definition and source of everything counted."""
    contracts_dir = Path(contracts_dir or REPO / "contracts")
    rubrics_dir = Path(rubrics_dir or REPO / "edu" / "data" / "rubrics")
    assessed = [a for a in attempts if a["mode"] == "assessed"]
    grid = program_grid(assessed)
    tasks = {}
    for task_id in grid["tasks"]:
        task = load_task(contracts_dir / "tasks" / f"{task_id}.json")
        rubric = load_rubric(rubrics_dir / f"{task_id}.json")
        tasks[task_id] = {
            "limits": [{"measure": name, "target": spec.get("target"), "max": spec.get("max"), "source": spec["source"]}
                       for name, spec in task["metrics"].items()
                       if isinstance(spec.get("source"), str) and spec["source"].strip() and ("target" in spec or "max" in spec)],
            "rules": [{"rule": rule["text"], "source": rule["source"]} for rule in rubric["rules"]
                      if isinstance(rule.get("source"), str) and rule["source"].strip()],
        }
    rows = [{"learner": learner, "task_id": task, **{k: cell["assessed"][k] for k in
             ("attempts", "completed", "passes", "no_verdict", "simulated_level", "best_time_s", "median_time_s",
              "assists", "attempts_with_help_flag")}}
            for learner, per_task in grid["cells"].items() for task, cell in per_task.items() if cell["assessed"]["attempts"]]
    return {"notice": NOTICE,
            "scope": ("Assessed attempts only; practice attempts are excluded. Assessed attempts get no hints or quiz "
                      "cards. If a recording shows any, the count is listed beside the attempt, not hidden."),
            "learners": len(grid["learners"]), "assessed_attempts": len(assessed),
            "attempts_not_scored": unscored, "rows": rows, "tasks": tasks,
            "limits_of_this_record": [
                "Best and median time use completed attempts only (started, ended, every step done).",
                "Scores come from a simulator. Whether they predict performance in the operating room has not been shown.",
                "The level is a simple mapping from pass rate on one task, for the demo. It is not a published scale.",
            ]}


def to_markdown(report: dict) -> str:
    """The insurer report as a plain document."""
    num = lambda v: "—" if v is None else f"{v:g}"
    lines = ["# Simulated training record", "", report["notice"], "", report["scope"], "",
             f"Learners: {report['learners']}. Assessed attempts: {report['assessed_attempts']}.", "",
             "| Learner | Task | Attempts | Completed | Passed | No verdict | Simulated level | Best time (s) | "
             "Median time (s) | Assists recorded | Attempts flagged for help |",
             "|---|---|---|---|---|---|---|---|---|---|---|"]
    for row in report["rows"]:
        lines.append(f"| {row['learner']} | {row['task_id']} | {row['attempts']} | {row['completed']} | {row['passes']} | "
                     f"{row['no_verdict']} | {num(row['simulated_level'])} | {num(row['best_time_s'])} | "
                     f"{num(row['median_time_s'])} | {row['assists']} | {row['attempts_with_help_flag']} |")
    lines += ["", "## What was measured, and where each limit comes from", ""]
    for task_id, task in report["tasks"].items():
        lines.append(f"### {task_id}")
        for limit in task["limits"]:
            bounds = ", ".join(f"{kind} {num(limit[kind])}" for kind in ("target", "max") if limit[kind] is not None)
            lines.append(f"- {limit['measure']}: {bounds}. Source: {limit['source']}")
        for rule in task["rules"]:
            lines.append(f"- Rule: {rule['rule']} Source: {rule['source']}")
        if not task["limits"] and not task["rules"]:
            lines.append("- No sourced limits or rules yet, so attempts at this task have no verdict.")
        lines.append("")
    lines += ["## Limits of this record", ""] + [f"- {text}" for text in report["limits_of_this_record"]]
    if report["attempts_not_scored"]:
        lines += ["", "## Recordings that could not be scored", ""]
        lines += [f"- {item['file']}: {item['reason']}" for item in report["attempts_not_scored"]]
    return "\n".join(lines) + "\n"


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(prog="python -m edu.reports", description="Program and insurer data exports.")
    parser.add_argument("what", choices=("grid", "insurer", "progress", "liability"))
    parser.add_argument("--sessions", action="append", type=Path, required=True, help="folder of sessions; repeat for more")
    parser.add_argument("--curriculum", default="laparoscopic_fundamentals", help="curriculum ID, for 'progress'")
    parser.add_argument("--format", choices=("json", "md"), default="json", help="'md' is for the insurer and liability reports")
    parser.add_argument("--out", type=Path)
    args = parser.parse_args(argv)
    try:
        render = to_markdown
        if args.what == "liability":
            from . import liability
            found = liability.collect(args.sessions)
            data, render = liability.liability_report(found["attempts"], found["unscored"]), liability.to_markdown
        else:
            found = collect(args.sessions)
            if args.what == "grid":
                data = program_grid(found["attempts"], found["unscored"])
            elif args.what == "progress":
                data = curriculum_progress(load_curriculum(args.curriculum), found["attempts"], found["unscored"])
            else:
                data = insurer_report(found["attempts"], found["unscored"])
        text = render(data) if args.what in ("insurer", "liability") and args.format == "md" else json.dumps(data, indent=2, allow_nan=False) + "\n"
        if args.out:
            args.out.parent.mkdir(parents=True, exist_ok=True)
            args.out.write_text(text, encoding="utf-8")
        else:
            sys.stdout.write(text)
    except (ScoringError, OSError, ValueError) as err:
        print(f"reports: {err}", file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
