"""Five-area assessment of one recorded attempt.

Reads the same files as the scorer (the session .jsonl, C's overlay log, the
task file) plus a benchmark file, `edu/data/benchmarks/<task_id>.json`, and
returns five areas with their measures and a weighted index.

Rules (AGENTS.md 2.6):
- Every value is computed here from the saved files; rerunning gives the same output.
- A measure earns points only against a published reference or a sourced rule.
  Everything else is shown raw with `points: null` and a reason.
- The index is not a pass line and never feeds `pass` or the level. Areas that
  could not be scored are left out of it, and `scored_weight` says how much of
  the hundred it rests on.
- Spoken-word tags come from the overlay log, where they were saved from a
  closed list. No text is read or judged here.
"""
from __future__ import annotations

import argparse
import json
import sys
from datetime import datetime
from pathlib import Path

from .score import REPO, ScoringError, _read_json, _read_text, read_header, score_file
from .smoothness import motion
from edu.attending.tags import TAGS
from edu.scorer.actions import actions

SCHEMA_VERSION = 1
AREAS = (("technical", "Technical skill"), ("safety", "Errors and safety"),
         ("decisions", "Decision-making and planning"), ("communication", "Communication and leadership"),
         ("learning", "Learning and retention"))


def load_benchmark(path) -> dict:
    bench = _read_json(path, "benchmark file")
    if not isinstance(bench, dict) or bench.get("schema_version") != SCHEMA_VERSION:
        raise ScoringError(f"benchmark file {path}: needs schema_version {SCHEMA_VERSION}")
    weights = bench.get("weights")
    if not isinstance(weights, dict) or set(weights) != {a for a, _ in AREAS} or sum(weights.values()) != 100:
        raise ScoringError(f"benchmark file {path}: weights must name the five areas and add up to 100")
    for row in bench.get("step_times", []):
        if row.get("source") not in bench.get("sources", {}) or not row.get("reference", 0) > 0 or not row.get("steps"):
            raise ScoringError(f"benchmark file {path}: step time {row.get('id')!r} needs steps, a reference above zero "
                               "and a named source")
    return bench


def _session(path: Path):
    """Events, tool samples and forces. The scorer has already validated the file."""
    events, samples, forces = [], {}, []
    for line in _read_text(path, "session").splitlines()[1:]:
        try:
            obj = json.loads(line)
        except json.JSONDecodeError:
            continue  # blank, or a cut-off last line the scorer has flagged
        if not isinstance(obj, dict):
            continue
        if "event" in obj:
            events.append(obj)
        elif "tool" in obj and "pos" in obj:
            samples.setdefault(obj["tool"], []).append((obj["t"], *obj["pos"]))
            if isinstance(obj.get("force"), (int, float)) and not isinstance(obj["force"], bool):
                forces.append(float(obj["force"]))
    return events, samples, forces


def _overlay(path):
    """Settings line, cards and spoken records from C's overlay log."""
    out = {"settings": None, "at": None, "cards": [], "said": []}
    if not path:
        return out
    for line in _read_text(path, "overlay log").splitlines():
        try:
            obj = json.loads(line)
        except json.JSONDecodeError:
            continue
        if not isinstance(obj, dict):
            continue
        if "session_id" in obj and "cmd" not in obj:
            out["settings"] = obj.get("settings") if isinstance(obj.get("settings"), dict) else None
            out["at"] = obj.get("at") if isinstance(obj.get("at"), str) else None
        elif obj.get("cmd") == "overlay_show":
            out["cards"].append(obj)
        elif isinstance(obj.get("said"), dict):
            out["said"].append(obj)
    return out


def _measure(mid, label, value, unit="", points=None, reference=None, source=None, why=None, **more):
    row = {"id": mid, "label": label, "value": value, "unit": unit, "points": points, "reference": reference,
           "source": source, "not_scored": None if points is not None else (why or "No published reference.")}
    row.update(more)
    return row


def _area(measures):
    scored = [m["points"] for m in measures if m["points"] is not None]
    return round(sum(scored) / len(scored), 3) if scored else None


def assess(session_path, *, overlay_log_path=None, contracts_dir=None, assets_dir=None,
           benchmarks_dir=None, history=None, base=None) -> dict:
    """`history` is the `learning` block from edu.reports.history, or None.
    `base` is this same recording's assessment without history, if already computed."""
    if base is not None and history is not None:
        return _with_history(base, history)
    session_path = Path(session_path)
    header = read_header(session_path)
    score = score_file(session_path, contracts_dir=contracts_dir, assets_dir=assets_dir,
                       overlay_log_path=overlay_log_path)
    bench_path = Path(benchmarks_dir or REPO / "edu" / "data" / "benchmarks") / f"{score['task_id']}.json"
    if not bench_path.is_file():
        raise ScoringError(f"no benchmark file for task {score['task_id']}, so the five areas cannot be assessed")
    bench = load_benchmark(bench_path)
    src = lambda key: bench["sources"].get(key, key)
    guide_path = REPO / "edu" / "data" / "guides" / f"{score['task_id']}.json"
    guide_sources = _read_json(guide_path, "step guide").get("sources", {}) if guide_path.is_file() else {}
    cited = lambda keys: "; ".join(str(guide_sources.get(k, k)) for k in keys) if isinstance(keys, list) else keys
    events, samples, forces = _session(session_path)
    log = _overlay(overlay_log_path)
    start = next((e["t"] for e in events if e["event"] == "task_start"), 0.0)
    end = next((e["t"] for e in events if e["event"] == "task_end"), max([e["t"] for e in events] or [start]))
    events = [e for e in events if start <= e["t"] <= end]
    done = {}
    for e in events:
        if e["event"].startswith("step_complete:"):
            done.setdefault(e["event"].split(":", 1)[1], e["t"])
    steps = list(_read_json(Path(contracts_dir or REPO / "contracts") / "tasks" / f"{score['task_id']}.json",
                            "task file")["steps"])

    # -- technical ---------------------------------------------------------
    technical = []
    for row in bench.get("step_times", []):
        first = steps.index(row["steps"][0])
        t_from = start if first == 0 else done.get(steps[first - 1])
        t_to = done.get(row["steps"][-1])
        if t_from is None or t_to is None or t_to <= t_from or any(s not in done for s in row["steps"]):
            technical.append(_measure(row["id"], row["label"], None, "s", reference=row["reference"],
                                      source=src(row["source"]), why="These steps were not all completed.",
                                      reference_kind=row["reference_kind"]))
            continue
        took = round(t_to - t_from, 1)
        technical.append(_measure(row["id"], row["label"], took, "s", round(min(1.0, row["reference"] / took), 3),
                                  row["reference"], src(row["source"]), reference_kind=row["reference_kind"]))
    if "path_m" in score["metrics"]:
        technical.append(_measure("path_m", "Instrument path", score["metrics"]["path_m"], "m"))
    smooth = motion(samples, start, end)
    for tool, found in smooth["smoothness"].items():
        technical.append(_measure(f"sparc:{tool}", f"Smoothness, {tool}", found["sparc"], "", source=smooth["source"],
                                  why=found["not_measured"] or "No published reference for this simulator."))
    technical.append(_measure("force_max_n", "Highest force on tissue", round(max(forces), 2) if forces else None, "N",
                              why="No published safe limit." if forces else "The simulator reported no force."))

    # -- errors and safety -------------------------------------------------
    cystic = set(bench.get("cystic", []))
    broken = [f.split(":", 1)[1] for f in score["flags"] if f.startswith("rule_broken:")]
    unsourced = any(f.startswith("unsourced_rule:") for f in score["flags"])
    acts = [e for e in events if e["event"].split(":")[0] in ("clip_placed", "cut")]
    contacts = [e["event"].split(":", 1)[1] for e in events if e["event"].startswith("critical_contact:")]
    wrong_acts = sum(1 for e in acts if e["event"].split(":", 1)[1] not in cystic)
    early_acts = sum(1 for e in acts if "critical_view" not in done or e["t"] < done["critical_view"])
    safety = [
        _measure("rules_followed", "Sourced safety rules followed", not broken,
                 points=None if (unsourced or not acts) else (0.0 if broken else 1.0), source=src("sages"),
                 why="A rule has no source." if unsourced else "No clip or cut was recorded, so the rules were not tested.",
                 broken=broken),
        _measure("errors_severe", "Severe errors", len({id(e) for e in acts if e["event"].split(":", 1)[1] not in cystic
                                                         or "critical_view" not in done or e["t"] < done["critical_view"]}),
                 why="Counted in the rules above.", wrong_structure=wrong_acts, before_critical_view=early_acts),
        _measure("errors_major", "Major errors", sum(1 for s in contacts if s not in cystic)),
        _measure("errors_minor", "Minor errors", sum(1 for s in contacts if s in cystic)),
        _measure("repeated_contacts", "Contacts repeated on a structure already touched",
                 len(contacts) - len(set(contacts)), why="No published reference for recovery."),
        _measure("clips", "Clips placed", sum(1 for e in acts if e["event"].startswith("clip_placed:"))),
    ]
    if "drops" in score["metrics"]:
        safety.append(_measure("drops", "Drops", score["metrics"]["drops"]))

    # -- decisions ---------------------------------------------------------
    answers = {}
    for e in events:
        if e["event"] == "overlay_answer":
            answers.setdefault(e["id"], e)
    first_act = min((e["t"] for e in acts), default=None)
    decisions = []
    for role, label in (("pause", "Paused to confirm the critical view before the first clip or cut"),
                        ("bailout", "Chose an accepted way out when the dissection stalled")):
        card = next((c for c in log["cards"] if c.get("role") == role and start <= c.get("t", start) <= end), None)
        if card is None:
            off = log["settings"] is not None and not log["settings"].get(f"{role}_card", True)
            why = ("No overlay log for this attempt." if not overlay_log_path else "This card was switched off."
                   if off else "The critical view was not reached." if role == "pause" else "The dissection did not stall.")
            decisions.append(_measure(f"{role}_decision", label, None, why=why))
            continue
        answer = answers.get(card["id"])
        in_time = answer is not None and (role != "pause" or first_act is None or answer["t"] <= first_act)
        good = bool(in_time and answer["choice"] in card.get("accept", []))
        decisions.append(_measure(f"{role}_decision", label, good, points=1.0 if good else 0.0,
                                  source=cited(card.get("source")) or src("sages"), answered=answer is not None,
                                  chosen=(card.get("options") or [None] * 9)[answer["choice"]]
                                  if answer and 0 <= answer["choice"] < len(card.get("options") or []) else None))
        decisions.append(_measure(f"{role}_response_s", "Time to answer", round(answer["t"] - card["t"], 1)
                                  if answer and "t" in card else None, "s", why="No published target decision time."))

    # -- communication -----------------------------------------------------
    transcript = bool(log["settings"] and log["settings"].get("transcript"))
    communication = []
    for tag, meaning in TAGS.items():
        count = sum(1 for s in log["said"] if tag in (s["said"].get("tags") or [])) if transcript else None
        communication.append(_measure(f"said:{tag}", meaning, count,
                                      why=None if transcript else "The transcript was switched off for this attempt."))
    communication.append(_measure("spoken_card_answers", "Cards answered by speaking",
                                  sum(1 for s in log["said"] if s["said"].get("choice") is not None)))

    # -- learning ----------------------------------------------------------
    met = benchmark_met(technical, safety)
    learning = [_measure("benchmark_met", "Met the benchmark on this attempt", met,
                         why="Used to count attempts; earns no points on its own.")]
    for row in (history or {}).get("measures", []):
        learning.append(row)
    if history is None:
        learning.append(_measure("history", "Attempt history", None,
                                 why="Not computed for a single recording; see edu/reports/history.py."))

    out = _total(header, score, bench, src, log, met, dict(technical=technical, safety=safety, decisions=decisions,
                                                           communication=communication, learning=learning))
    out["clips_and_cuts"] = actions(dict(header, task_id=score["task_id"]), events, samples, log, assets_dir=assets_dir)
    return out


def _with_history(base, history):
    """The same assessment with the learning area filled in and the index recomputed."""
    out = json.loads(json.dumps(base))
    learning = next(a for a in out["areas"] if a["id"] == "learning")
    learning["measures"] = [m for m in learning["measures"] if m["id"] != "history"] + history["measures"]
    total, weight_used = 0.0, 0
    for area in out["areas"]:
        area["points"] = _area(area["measures"])
        if area["points"] is not None:
            total += area["points"] * area["weight"]
            weight_used += area["weight"]
    out.update(index=round(100 * total / weight_used, 1) if weight_used else None, scored_weight=weight_used)
    return out


def _total(header, score, bench, src, log, met, groups):
    areas, total, weight_used = [], 0.0, 0
    framework = bench.get("framework") or {}
    for area_id, label in AREAS:
        points = _area(groups[area_id])
        weight = bench["weights"][area_id]
        if points is not None:
            total += points * weight
            weight_used += weight
        areas.append({"id": area_id, "label": label, "weight": weight, "points": points,
                      "measures": groups[area_id], "not_measured": bench.get("not_measured", {}).get(area_id, []),
                      "relates_to": framework.get("areas", {}).get(area_id, [])})
    return {
        "schema_version": SCHEMA_VERSION, "session_id": header["session_id"], "task_id": score["task_id"],
        "mode": score["mode"], "assists": score["assists"], "complete": not any(
            f.startswith("missing_step:") or f == "no_task_end" for f in score["flags"]),
        "label": bench["label"], "notice": bench["notice"],
        "index": round(100 * total / weight_used, 1) if weight_used else None, "scored_weight": weight_used,
        "weights_basis": bench["weights_basis"], "points_basis": bench["points_basis"],
        "severity": bench.get("severity"), "context": [dict(c, source=src(c["source"])) for c in bench.get("context", [])],
        "benchmark_met": met, "benchmark_met_basis": bench.get("benchmark_met", {}).get("basis"),
        "framework": {k: framework[k] for k in ("reference", "source", "notice", "basis")} if framework else None,
        "settings": log["settings"], "recorded_at": log["at"], "areas": areas,
    }


def benchmark_met(technical, safety):
    """True, False, or None when a scored time or the rules could not be judged."""
    times = [m["points"] for m in technical if m["id"].endswith("_time_s")]
    rules = next(m["points"] for m in safety if m["id"] == "rules_followed")
    if not times or None in times or rules is None:
        return None
    return all(p >= 1.0 for p in times) and rules == 1.0


def parse_time(text):
    """A saved ISO time, or None."""
    try:
        return datetime.fromisoformat(text)
    except (TypeError, ValueError):
        return None


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(prog="python -m edu.scorer.areas",
                                     description="Five-area assessment of a recorded session (.jsonl).")
    parser.add_argument("session")
    parser.add_argument("--overlay-log")
    args = parser.parse_args(argv)
    try:
        print(json.dumps(assess(args.session, overlay_log_path=args.overlay_log), indent=2))
    except ScoringError as err:
        print(f"error: {err}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
