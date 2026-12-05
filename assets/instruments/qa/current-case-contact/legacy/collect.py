#!/usr/bin/env python3
"""Combine only the scalar legacy summary receipts; never publish intermediate case data."""

import argparse, json
from pathlib import Path
from hydrate import MAIN, P139, P144, P147, H

BASE = (
    "rollback",
    "hook",
    "scissors",
    "clip_base",
    "playback",
    "action",
    "blades",
    "controls",
    "grasper",
    "regions",
    "reach",
    "clip_active_gauge",
    "merged_runtime",
)


def collect(work, manifest, optional):
    verified = json.loads(manifest.read_text())
    assert (
        verified["main"] == MAIN
        and verified["instruments"] == P147
        and len(verified["files"]) == 43
    )
    d = {
        "schema": "historical-case-regression-summary/v2",
        "case_and_runtime_sha": MAIN,
        "owner_git_revisions": {
            "revision_139": P139,
            "revision_144": P144,
            "revision_147": P147,
        },
        "verified_sha256_lock_sha256": H(manifest.read_bytes()),
        "input_files": 43,
        "units": "mm unless suffixed otherwise; signed probe gap >0 means miss",
        "unity_executed": False,
        "results": {},
    }
    for k in (*BASE, *(("clip_variant",) if optional else ())):
        j = json.loads((work / k / "summary.json").read_bytes())
        if k == "scissors":
            j.pop("model_keys")
            j["slots"] = {
                "span_projected_in_synthetic_wall_slots": [
                    {
                        a: b
                        for a, b in x.items()
                        if a != "blade_pair_closed_or_posed_bbox_root_mm"
                    }
                    for x in j["slots"]["blade_wall_fixtures"]
                ]
            }
        if k == "blades":
            assert j["current_case"] == MAIN
        if k == "merged_runtime":
            assert j["current_case"] == MAIN
        if k == "action":
            assert all(
                "main_patch_masks" in o and len(o["main_patch_masks"]) == 8
                for o in j["case_results"].values()
            )
            assert len(j["reference_checks"]) == 2
        d["results"][k] = j
    return (json.dumps(d, indent=2, sort_keys=True, allow_nan=False) + "\n").encode()


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--work", type=Path, required=True)
    p.add_argument("--verified", type=Path, required=True)
    p.add_argument("--out", type=Path, required=True)
    p.add_argument("--include-external-clip", action="store_true")
    a = p.parse_args()
    a.out.write_bytes(collect(a.work, a.verified, a.include_external_clip))
