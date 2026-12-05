"""Liability estimate per learner, from the simulated performance index.

    python -m edu.reports liability --sessions DIR [--format md]

Each index point moves the estimate: an index is turned into a distance from a
reference average (edu/data/liability_reference.json), and the published-range
model in edu/research/chole_risk_model gives the expected complication and
malpractice cost and the claim rate at that distance. The change between a
learner's first and latest assessed attempt is the estimated reduction.

This is an estimate, not a score (AGENTS.md 2.6). It never feeds `pass`, the
level or the index. Two of its inputs have no published source: how well a
simulator score tracks operative skill, and the reference average and spread
of the index. It is reported with its range and limits and is not an
individual's risk.

Rules it keeps:
- Assessed `chole_cvs` attempts only; the model covers no other operation.
- The index of each attempt is computed by edu.scorer.areas from the saved files.
- An index further than `max_sd_from_mean` from the reference average is read
  at that limit, and the row says so.
"""
from __future__ import annotations

import functools
import json
from pathlib import Path

from edu.research.chole_risk_model import model
from edu.scorer import ScoringError
from edu.scorer.areas import assess
from edu.scorer.score import REPO, read_header

TASK_ID = "chole_cvs"
REFERENCE = REPO / "edu" / "data" / "liability_reference.json"
NOTICE = ("Estimate from published ranges and unsourced assumptions. Not a validated prediction, not an individual's "
          "risk and not a basis for a premium. Simulated training only. Not for clinical use.")
LIMITS = [
    "No study links a simulator score to claims or cost for this operation. The link from score to operative skill "
    "is an assumption (correlation 0.2 to 0.6); the rest comes from published ranges listed in "
    "edu/research/chole_risk_model/README.md.",
    "The reference average and spread of the index are an assumption, not published norms. Changing them changes "
    "every figure here.",
    "The ranges at different index values overlap heavily. The estimate supports a direction for a group, not a "
    "ranking of individuals.",
    "The simulated performance index is this simulator's own formula and is not a measure of clinical competence.",
    "Figures are per operation, in US dollars, not adjusted for inflation; defence costs are left out.",
]
METRICS = ("total_cost_per_case_usd", "claims_per_1000")


def load_reference(path=REFERENCE) -> dict:
    ref = json.loads(Path(path).read_text(encoding="utf-8"))
    for key in ("index_mean", "index_sd", "max_sd_from_mean"):
        if not isinstance(ref.get(key), (int, float)) or isinstance(ref[key], bool):
            raise ScoringError(f"liability reference: {key} must be a number")
    if ref["index_sd"] <= 0 or ref["max_sd_from_mean"] <= 0:
        raise ScoringError("liability reference: index_sd and max_sd_from_mean must be above zero")
    if not str(ref.get("basis", "")).strip():
        raise ScoringError("liability reference: basis must say where the numbers come from")
    return ref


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
    """Per draw: the two inputs that set the slope, and each metric at the average risk across the reference group."""
    inputs, out = model.simulate(draws=draws, seed=seed)
    q, mult = model.QUARTILES[0], out["risk_multiplier"][model.QUARTILES[0]]
    return (list(zip(inputs["transfer_rho"], inputs["skill_or"])),
            {m: [v / k for v, k in zip(out[m][q], mult)] for m in METRICS})


def _range(values, digits=2):
    values = sorted(values)
    return {"median": round(model.percentile(values, 50), digits), "p5": round(model.percentile(values, 5), digits),
            "p95": round(model.percentile(values, 95), digits)}


def _z(index, ref):
    z = (index - ref["index_mean"]) / ref["index_sd"]
    return max(-ref["max_sd_from_mean"], min(ref["max_sd_from_mean"], z)), abs(z) > ref["max_sd_from_mean"]


def _at(index, ref, slopes, base):
    z, _ = _z(index, ref)
    mult = [model.score_risk_multiplier(z, rho, skill_or) for rho, skill_or in slopes]
    return {m: [b * k for b, k in zip(base[m], mult)] for m in METRICS}


def liability_report(attempts, unscored=(), reference=None, draws=model.DRAWS, seed=model.SEED) -> dict:
    """`attempts`: dicts with `user_id`, `session_id`, `index` (number or None) and `at` (text or None)."""
    ref = reference or load_reference()
    slopes, base = _draws(draws, seed)
    by_learner = {}
    for a in sorted(attempts, key=lambda a: (a.get("at") is None, a.get("at") or "", a["session_id"])):
        if a["index"] is not None:
            by_learner.setdefault(a["user_id"], []).append(a)
    rows, changes = [], []
    for learner in sorted(by_learner):
        mine = by_learner[learner]
        first, latest = _at(mine[0]["index"], ref, slopes, base), _at(mine[-1]["index"], ref, slopes, base)
        change = {m: [b - a for a, b in zip(first[m], latest[m])] for m in METRICS}
        changes.append(change)
        rows.append({"learner": learner, "attempts": len(mine),
                     "first_index": mine[0]["index"], "latest_index": mine[-1]["index"],
                     "index_beyond_limit": _z(mine[0]["index"], ref)[1] or _z(mine[-1]["index"], ref)[1],
                     "estimate": {m: _range(latest[m]) for m in METRICS},
                     "change_first_to_latest": {m: _range(change[m]) for m in METRICS},
                     "sessions": [x["session_id"] for x in mine]})
    cohort = {m: _range([sum(c[m][i] for c in changes) / len(changes) for i in range(len(slopes))])
              for m in METRICS} if changes else None
    return {"notice": NOTICE, "task_id": TASK_ID, "scope": "Assessed attempts only; practice attempts are excluded.",
            "reference": {k: ref[k] for k in ("index_mean", "index_sd", "max_sd_from_mean", "basis")},
            "model": {"draws": draws, "seed": seed, "source": "edu/research/chole_risk_model"},
            "at_reference_mean": {m: _range(v) for m, v in _at(ref["index_mean"], ref, slopes, base).items()},
            "learners": len(rows), "assessed_attempts": sum(r["attempts"] for r in rows),
            "attempts_without_index": sum(1 for a in attempts if a["index"] is None),
            "attempts_not_scored": list(unscored), "rows": rows,
            "mean_change_per_learner": cohort, "limits": LIMITS}


def to_markdown(report: dict) -> str:
    cost = lambda r: f"${r['median']:,.0f} (${r['p5']:,.0f} to ${r['p95']:,.0f})"
    rate = lambda r: f"{r['median']:.2f} ({r['p5']:.2f} to {r['p95']:.2f})"
    ref = report["reference"]
    lines = ["# Liability estimate from the simulated performance index", "", report["notice"], "", report["scope"], "",
             f"Learners: {report['learners']}. Assessed attempts with an index: {report['assessed_attempts']}.", "",
             f"Reference index: average {ref['index_mean']:g}, spread (standard deviation) {ref['index_sd']:g}. "
             f"{ref['basis']}", "",
             "Each figure is a median with its 90% range, per operation. A negative change is an estimated reduction.", "",
             f"At the reference average: cost {cost(report['at_reference_mean']['total_cost_per_case_usd'])}, "
             f"claims per 1,000 operations {rate(report['at_reference_mean']['claims_per_1000'])}.", ""]
    if report["rows"]:
        lines += ["| Learner | Attempts | First index | Latest index | Estimated cost | Change in cost, first to latest | "
                  "Change in claims per 1,000 |", "|---|---|---|---|---|---|---|"]
        for r in report["rows"]:
            mark = " (read at the limit)" if r["index_beyond_limit"] else ""
            lines.append(f"| {r['learner']} | {r['attempts']} | {r['first_index']:g} | {r['latest_index']:g}{mark} | "
                         f"{cost(r['estimate']['total_cost_per_case_usd'])} | "
                         f"{cost(r['change_first_to_latest']['total_cost_per_case_usd'])} | "
                         f"{rate(r['change_first_to_latest']['claims_per_1000'])} |")
        lines += ["", f"Mean change per learner: cost {cost(report['mean_change_per_learner']['total_cost_per_case_usd'])}, "
                      f"claims per 1,000 operations {rate(report['mean_change_per_learner']['claims_per_1000'])}.", ""]
    else:
        lines += [f"No assessed {report['task_id']} attempt with an index was found.", ""]
    lines += ["## Limits of this estimate", ""] + [f"- {text}" for text in report["limits"]]
    if report["attempts_not_scored"]:
        lines += ["", "## Recordings that could not be scored", ""]
        lines += [f"- {item['file']}: {item['reason']}" for item in report["attempts_not_scored"]]
    return "\n".join(lines) + "\n"
