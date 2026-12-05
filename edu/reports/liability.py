"""Liability estimate per learner: where a learner's simulated performance
index sits among the cohort, and what the published-range model in
edu/research/chole_risk_model says about cost and claims for that quarter.

    python -m edu.reports liability --sessions DIR [--format md]

This is an estimate, not a score (AGENTS.md 2.6). It never feeds `pass`, the
level or the index. It rests on one assumption with no source (how well a
simulator score tracks operative skill) and on a rank within this cohort, so
it is reported with its range and its limits and is not an individual's risk.

Rules it keeps:
- Assessed `chole_cvs` attempts only; the model covers no other operation.
- The index of each attempt is computed by edu.scorer.areas from the saved files.
- A learner is placed in a quarter by their latest index against the cohort's
  latest indexes. Their first attempt is placed against the same cut points,
  so the change between the two is the learner's own movement.
- Fewer than four learners: nobody is placed and no figure is shown.
"""
from __future__ import annotations

import functools
import statistics
from pathlib import Path

from edu.research.chole_risk_model import model
from edu.scorer import ScoringError
from edu.scorer.areas import assess
from edu.scorer.score import read_header

TASK_ID = "chole_cvs"
MIN_LEARNERS = 4
NOTICE = ("Estimate from published ranges and one unsourced assumption, by cohort quarter. Not a validated prediction, "
          "not an individual's risk and not a basis for a premium. Simulated training only. Not for clinical use.")
LIMITS = [
    "No study links a simulator score to claims or cost for this operation. The link from score to operative skill "
    "is an assumption (correlation 0.2 to 0.6); the rest comes from published ranges listed in "
    "edu/research/chole_risk_model/README.md.",
    "A quarter is a rank within this cohort, not against surgeons in general. If every learner improves equally, "
    "nobody changes quarter and the estimated change is zero.",
    "The ranges of neighbouring quarters overlap heavily. The estimate supports a direction for a group, not a "
    "ranking of individuals.",
    "The simulated performance index is this simulator's own formula and is not a measure of clinical competence.",
    "Figures are per operation, in US dollars, not adjusted for inflation; defence costs are left out.",
]
METRICS = ("total_cost_per_case_usd", "claims_per_1000")


def collect(session_dirs, overlay_dirs=(), **dirs) -> dict:
    """Index of every assessed chole_cvs recording found. Returns {"attempts", "unscored"}."""
    attempts, unscored, seen = [], [], set()
    for folder in session_dirs:
        folder = Path(folder)
        if not folder.is_dir():
            raise ScoringError(f"session folder {folder} does not exist")
        for path in sorted(folder.glob("*.jsonl")):
            if path.name.endswith(".overlay.jsonl") or path.is_symlink() or not path.is_file():
                continue
            try:
                header = read_header(path)
                if header.get("task_id") != TASK_ID or header.get("mode") != "assessed":
                    continue
                user_id, session_id = header.get("user_id"), header.get("session_id")
                if not isinstance(user_id, str) or not user_id.strip():
                    raise ScoringError("header has no text user_id, so the attempt belongs to no learner")
                if session_id in seen:
                    raise ScoringError("same session_id as an earlier file; counted once")
                overlay = next((c for c in [path.with_name(path.stem + ".overlay.jsonl")] +
                                [Path(d) / f"{path.stem}.overlay.jsonl" for d in overlay_dirs] if c.is_file()), None)
                found = assess(path, overlay_log_path=overlay, **dirs)
            except Exception as err:  # listed, never hidden and never fatal
                unscored.append({"file": path.name, "reason": str(err) or type(err).__name__})
                continue
            seen.add(session_id)
            attempts.append({"session_id": session_id, "user_id": user_id, "index": found["index"],
                             "at": found["recorded_at"]})
    return {"attempts": attempts, "unscored": unscored}


@functools.lru_cache(maxsize=2)
def _draws(draws, seed):
    return model.simulate(draws=draws, seed=seed)[1]


def _range(values, digits=2):
    values = sorted(values)
    return {"median": round(model.percentile(values, 50), digits), "p5": round(model.percentile(values, 5), digits),
            "p95": round(model.percentile(values, 95), digits)}


def _quarter(index, cuts):
    return sum(index > cut for cut in cuts)  # 0 is the bottom quarter


def liability_report(attempts, unscored=(), draws=model.DRAWS, seed=model.SEED) -> dict:
    """`attempts`: dicts with `user_id`, `session_id`, `index` (number or None) and `at` (text or None)."""
    by_learner = {}
    for a in sorted(attempts, key=lambda a: (a.get("at") is None, a.get("at") or "", a["session_id"])):
        if a["index"] is not None:
            by_learner.setdefault(a["user_id"], []).append(a)
    report = {"notice": NOTICE, "task_id": TASK_ID, "scope": "Assessed attempts only; practice attempts are excluded.",
              "learners": len(by_learner), "assessed_attempts": sum(len(v) for v in by_learner.values()),
              "attempts_without_index": sum(1 for a in attempts if a["index"] is None),
              "attempts_not_scored": list(unscored), "model": {"draws": draws, "seed": seed,
                                                               "source": "edu/research/chole_risk_model"},
              "placed": len(by_learner) >= MIN_LEARNERS, "quarters": [], "rows": [], "limits": LIMITS}
    if not report["placed"]:
        report["why_not_placed"] = (f"{len(by_learner)} learner(s) with an assessed {TASK_ID} index; a quarter needs "
                                    f"at least {MIN_LEARNERS}.")
        return report
    out = _draws(draws, seed)
    cuts = statistics.quantiles([v[-1]["index"] for v in by_learner.values()], n=4, method="inclusive")
    report["cut_points"] = [round(c, 2) for c in cuts]
    report["quarters"] = [{"quarter": n + 1, "label": label, **{m: _range(out[m][label]) for m in METRICS}}
                          for n, label in enumerate(model.QUARTILES)]
    for learner in sorted(by_learner):
        mine = by_learner[learner]
        first, latest = _quarter(mine[0]["index"], cuts), _quarter(mine[-1]["index"], cuts)
        a, b = model.QUARTILES[first], model.QUARTILES[latest]
        report["rows"].append({
            "learner": learner, "attempts": len(mine), "first_index": mine[0]["index"], "latest_index": mine[-1]["index"],
            "first_quarter": first + 1, "latest_quarter": latest + 1,
            "estimate": {m: _range(out[m][b]) for m in METRICS},
            "change_first_to_latest": {m: _range([y - x for x, y in zip(out[m][a], out[m][b])]) for m in METRICS},
            "sessions": [x["session_id"] for x in mine]})
    return report


def to_markdown(report: dict) -> str:
    span = lambda r, money=True: (f"${r['median']:,.0f} (${r['p5']:,.0f} to ${r['p95']:,.0f})" if money
                                  else f"{r['median']:.2f} ({r['p5']:.2f} to {r['p95']:.2f})")
    lines = ["# Liability estimate by cohort quarter", "", report["notice"], "", report["scope"], "",
             f"Learners: {report['learners']}. Assessed attempts with an index: {report['assessed_attempts']}.", ""]
    if not report["placed"]:
        lines += [f"No estimate: {report['why_not_placed']}", ""]
    else:
        lines += ["Median and 90% range. Quarter 1 is the bottom quarter of the cohort by latest index.", "",
                  "| Quarter | Expected cost per operation | Claims per 1,000 operations |", "|---|---|---|"]
        lines += [f"| {q['quarter']} | {span(q['total_cost_per_case_usd'])} | {span(q['claims_per_1000'], False)} |"
                  for q in report["quarters"]]
        lines += ["", "| Learner | Attempts | First index | Latest index | Quarter, first to latest | "
                      "Estimated cost per operation | Change in cost, first to latest |", "|---|---|---|---|---|---|---|"]
        for r in report["rows"]:
            change = ("no change of quarter" if r["first_quarter"] == r["latest_quarter"]
                      else span(r["change_first_to_latest"]["total_cost_per_case_usd"]))
            lines.append(f"| {r['learner']} | {r['attempts']} | {r['first_index']:g} | {r['latest_index']:g} | "
                         f"{r['first_quarter']} to {r['latest_quarter']} | "
                         f"{span(r['estimate']['total_cost_per_case_usd'])} | {change} |")
        lines.append("")
    lines += ["## Limits of this estimate", ""] + [f"- {text}" for text in report["limits"]]
    if report["attempts_not_scored"]:
        lines += ["", "## Recordings that could not be scored", ""]
        lines += [f"- {item['file']}: {item['reason']}" for item in report["attempts_not_scored"]]
    return "\n".join(lines) + "\n"
