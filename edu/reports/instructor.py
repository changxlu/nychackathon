"""Instructor view of one attempt, as rows ready to display.

    GET /api/attempts/<id>/instructor   (edu/app/server.py)

For the educator or instructor only; the student view never requests it. It
restates what edu.scorer.areas computed for the attempt (index, areas, rubric
rules, error counts, measures) and adds the liability estimate from
edu.reports.liability. Every number is computed here in code from the recorded
session (AGENTS.md 2.6); the simulator only draws the rows.

The liability estimate is for `chole_cvs` only. edu.reports.liability counts
assessed attempts only in a learner's record; here one attempt is read at its
own index whatever its mode, and a practice attempt is labelled as outside
that record.
"""
from __future__ import annotations

import json

from edu.reports import liability
from edu.scorer.score import REPO

SCHEMA_VERSION = 1
NOTICE = "Instructor view. Simulated training record. Not for clinical use. Not a certification."
RUBRICS = REPO / "edu" / "data" / "rubrics"


def _num(value, unit=""):
    if value is None:
        return "not measured"
    if isinstance(value, bool):
        return "yes" if value else "no"
    text = f"{value:g}" if isinstance(value, (int, float)) else str(value)
    return f"{text} {unit}".strip()


def _row(label, value, note=None, flag=None):
    row = {"label": str(label), "value": str(value)}
    if note:
        row["note"] = str(note)
    if flag:
        row["flag"] = flag  # "ok" or "bad": the only two colours the view may add
    return row


def _rules(task_id, broken, judged, rubrics_dir):
    path = rubrics_dir / f"{task_id}.json"
    if not path.is_file():
        return []
    rules = json.loads(path.read_text(encoding="utf-8")).get("rules", [])
    rows = []
    for r in rules:
        if r["id"] in broken:
            rows.append(_row(r["text"], "Broken", r.get("source"), "bad"))
        elif judged:
            rows.append(_row(r["text"], "Followed", r.get("source"), "ok"))
        else:  # no clip or cut was recorded: the scorer does not call the rule followed
            rows.append(_row(r["text"], "Not tested", r.get("source")))
    return rows


def _liability_rows(assessed, draws, seed, reference):
    index, mode = assessed["index"], assessed["mode"]
    if assessed["task_id"] != liability.TASK_ID:
        return [_row("Estimate", "not available", "The model covers laparoscopic cholecystectomy only.")]
    if index is None:
        return [_row("Estimate", "not available", "This attempt has no index.")]
    report = liability.liability_report(
        [{"user_id": "attempt", "session_id": assessed["session_id"], "index": index, "at": None}],
        reference=reference, draws=draws, seed=seed)
    row, ref = report["rows"][0], report["at_reference_mean"]
    cost = lambda r: f"${r['median']:,.0f} (${r['p5']:,.0f} to ${r['p95']:,.0f})"
    rate = lambda r: f"{r['median']:.2f} ({r['p5']:.2f} to {r['p95']:.2f})"
    rows = [
        _row("Cost per operation at this index", cost(row["estimate"]["total_cost_per_case_usd"]), "Median and 90% range."),
        _row("Claims per 1,000 operations at this index", rate(row["estimate"]["claims_per_1000"])),
        _row("Cost per operation at the reference average", cost(ref["total_cost_per_case_usd"])),
        _row("Claims per 1,000 at the reference average", rate(ref["claims_per_1000"])),
        _row("Reference index", f"average {report['reference']['index_mean']:g}, spread {report['reference']['index_sd']:g}",
             report["reference"]["basis"]),
    ]
    if row["index_beyond_limit"]:
        rows.append(_row("Index", "read at the limit", "Further from the reference average than the model reads."))
    if mode != "assessed":
        rows.append(_row("Attempt", "practice", "Practice attempts are not part of a learner's assessed record."))
    return rows


def instructor_view(assessed: dict, *, draws=liability.model.DRAWS, seed=liability.model.SEED, reference=None,
                    rubrics_dir=RUBRICS) -> dict:
    """`assessed` is the output of edu.scorer.areas.assess for one recording."""
    areas = {a["id"]: a for a in assessed["areas"]}
    index = assessed["index"]
    rule_measure = next((m for m in areas.get("safety", {}).get("measures", []) if m["id"] == "rules_followed"), {})
    broken = rule_measure.get("broken") or []
    met = assessed.get("benchmark_met")  # None when a timed step or the rules could not be judged

    summary = [_row(assessed["label"], "no index" if index is None else f"{index:g} of 100", assessed["notice"]),
               _row("Benchmark on this attempt", "not judged" if met is None else "met" if met else "not met",
                    assessed.get("benchmark_met_basis"), None if met is None else "ok" if met else "bad"),
               _row("Help used", _num(assessed.get("assists")))]
    for area in assessed["areas"]:
        points = area["points"]
        summary.append(_row(f"{area['label']} (weight {area['weight']:g})",
                            "not scored" if points is None else f"{points * area['weight']:.1f} of {area['weight']:g}",
                            "; ".join(area.get("not_measured") or []) or None))

    measures = []
    for area in assessed["areas"]:
        if area["id"] == "learning":  # attempt counts and re-tests: the web app's skill record shows them
            continue
        for m in area["measures"]:
            # Smoothness and spoken-call counts are on the web report; a measure with no value has nothing to show.
            if m["id"] == "rules_followed" or m["id"].startswith(("sparc:", "said:")) or m["value"] is None:
                continue
            value = _num(m["value"], m.get("unit") or "")
            if m.get("reference") is not None:
                value += f" (reference {_num(m['reference'], m.get('unit') or '')})"
            measures.append(_row(m["label"], value, m.get("not_scored") or m.get("reference_kind")))

    rules = _rules(assessed["task_id"], broken, rule_measure.get("points") is not None, rubrics_dir)
    sections = [{"title": "Simulated performance index", "rows": summary}]
    if rules:
        sections.append({"title": "Rubric: sourced safety rules", "rows": rules})
    sections.append({"title": "Measures", "rows": measures})
    sections.append({"title": "Liability estimate", "note": liability.NOTICE,
                     "rows": _liability_rows(assessed, draws, seed, reference)})

    if index is None:
        dex = "I watched this run. It has no index, so I have no summary."
    else:
        dex = f"I watched this run. Simulated performance index {index:g} of 100."
        if rules and rule_measure.get("points") is None and not broken:
            dex += " The safety rules were not tested."
        elif rules:
            dex += f" Safety rules broken: {len(broken)} of {len(rules)}."
    return {"schema_version": SCHEMA_VERSION, "view": "instructor", "session_id": assessed["session_id"],
            "task_id": assessed["task_id"], "mode": assessed["mode"], "notice": NOTICE, "dex": dex,
            "sections": sections}
