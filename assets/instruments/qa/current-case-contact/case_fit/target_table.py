#!/usr/bin/env python3
"""Human-readable view of *all* selected-pose clearance brackets; no independent spatial inputs."""

import argparse, json, math
from pathlib import Path

COLUMNS = [
    "cystic_duct",
    "cystic_artery",
    "common_bile_duct",
    "common_hepatic_duct",
    "right_hepatic_artery",
]


def render(data):
    lead = [
        "# Clearance at each authored target",
        "",
        "Selected rigid-mesh path only. `rim not registered` means the active rim misses the fat-wall registration gate, **not** a critical-wall collision. Any other nonqualifying row is labeled with its recorded reason, not a usable approach. All five columns are distances in **mm**, measured across the entire 120 mm approach and, for jawed tools, full closure. `lo…hi` encloses the minimum; bounds below are rounded outwards. `HIT` = observed triangle intersection; `target` = intentional anatomy, tested separately for entry/engagement. For every closest part, jaw fraction, insertion depth and target-contact check, see [machine results](results.json) and [flat data](per_structure.csv).",
        "",
        "CD = cystic duct; CA = cystic artery; CBD = common bile duct; CHD = **common hepatic duct**; RHA = **right hepatic artery**. Vectors below point inwards (tool +Z, glTF case space); rolls are degrees. Printed vectors are rounded for reading; replay the full matrices in JSON. Index numbers match zero-based source arrays.",
        "",
    ]
    for case in ("case_001", "case_004"):
        lead += [
            f"## {case} · [pinned source targets](https://github.com/changxlu/nychackathon/blob/{data['main_commit']}/assets/{case}/step_targets.json)",
            "",
            "| Source step / index (s) | Outcome | Tool +Z (x, y, z); roll | CD | CA | CBD | CHD | RHA |",
            "|---|---|---|---:|---:|---:|---:|---:|",
        ]
        for t in data["targets"]:
            if t["case"] != case:
                continue
            label = (
                f"{t['step']} / {t['index']}"
                + ((" " + t["face"]) if t["face"] else "")
                + f" ({t['s']:g})"
            )
            direction = (
                "("
                + ", ".join(f"{a:+.3f}" for a in t["insertion_direction"])
                + f"); {t['roll_deg']}°"
            )
            outcome = (
                "candidate"
                if t["status"] == "CANDIDATE"
                else (
                    f"**rim not registered** ({t['engagement']['target_point_to_wall_mm']:.4f} mm to fat)"
                    if t["failure_reasons"]
                    == ["active_rim_not_registered_to_intended_fat_surface"]
                    else "**not qualified**: " + ", ".join(t["failure_reasons"])
                )
            )
            cells = []
            for s in COLUMNS:
                r = t["other_critical"].get(s)
                cells.append(
                    "target"
                    if r is None
                    else (
                        "**HIT**"
                        if r["collision"]
                        else f"{math.floor(r['lower_mm']*1000)/1000:.3f}…{math.ceil(r['upper_mm']*1000)/1000:.3f}"
                    )
                )
            lead += ["| " + " | ".join([label, outcome, direction] + cells) + " |"]
        lead.append("")
    return "\n".join(lead) + "\n"


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--results", required=True)
    p.add_argument("--out", required=True)
    a = p.parse_args()
    Path(a.out).write_text(render(json.loads(Path(a.results).read_text())))
