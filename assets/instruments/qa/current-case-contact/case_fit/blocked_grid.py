#!/usr/bin/env python3
"""Secondary failure-only screen; no clearance or engagement claims from a non-hit."""

import argparse, json
from collections import Counter
from pathlib import Path
import numpy as np
import fcl
from geometry import Inputs, Tool, MAIN, rot, unit, require
from audit import load_case, js


def classify(targets):
    """Separate targeted supplemental screening from the primary outcome; zero failures is valid."""
    eligible = []
    unsupported = []
    for q in targets:
        require(
            q["status"] in ("CANDIDATE", "NO_QUALIFYING_PATH_IN_TESTED_SET"),
            "unknown primary status",
        )
        if q["status"] == "CANDIDATE":
            continue
        binding = {k: q[k] for k in ("case", "step", "index", "face")}
        if (
            q["step"] == "clip_artery"
            and q["tool"] == "clip_applier"
            and q["other_critical"]["right_hepatic_artery"]["collision"]
        ):
            eligible.append(binding)
        else:
            unsupported.append(binding)
    return eligible, unsupported


def run(repo, cache, results, out):
    source = json.loads(Path(results).read_text())
    require(
        source["main_commit"] == MAIN and len(source["targets"]) == 40,
        "not full pinned result set",
    )
    keys = [(q["case"], q["step"], q["index"], q["face"]) for q in source["targets"]]
    require(len(set(keys)) == 40, "duplicate primary binding")
    eligible, unsupported = classify(source["targets"])
    wanted = {(q["case"], q["step"], q["index"]) for q in eligible}
    ins = Inputs(repo, cache)
    tool = Tool("clip_applier", ins)  # verify canonical loader even if there is no grid to run
    rows = []
    for case in ["case_001", "case_004"]:
        ts, ms, obs = load_case(ins, case)
        ob = obs["right_hepatic_artery"]
        for t in ts:
            if (case, t["step"], t["index"]) not in wanted:
                continue
            for station in (344.65900001364776, 342.1252460536455, 340.5, 345.4):
                tool = Tool("clip_applier", ins)
                tool.anchor = np.array([0.0, 0.0, station])
                tool.cache.clear()
                tan = t["tan"]
                outward = unit(t["app"] - tan * (t["app"] @ tan))
                hist = Counter()
                no_hit = 0
                n = 0
                for beta in (0, -12, 12, -38, 38, -50, 50):
                    for az in range(0, 360, 10):
                        zp = -(rot(tan, az) @ outward)
                        z = unit(np.cos(np.deg2rad(beta)) * zp + np.sin(np.deg2rad(beta)) * tan)
                        x0 = unit(tan - z * (tan @ z))
                        for roll in range(0, 360, 15):
                            n += 1
                            x = rot(z, roll) @ x0
                            R = np.column_stack((x, np.cross(z, x), z))
                            for w, c in ((0.0, 0.0), (0.0, 1.0), (0.0, 0.5), (6.0, 0.0)):
                                obj = tool.pose(c)[0]
                                obj.setTransform(fcl.Transform(R, t["pos"] - w * z))
                                if fcl.collide(
                                    obj,
                                    ob,
                                    fcl.CollisionRequest(num_max_contacts=1),
                                    fcl.CollisionResult(),
                                ):
                                    hist[f"withdrawal_{w:g}_mm_closure_{c:g}"] += 1
                                    break
                            else:
                                no_hit += 1
                require(n == 6048 and sum(hist.values()) + no_hit == n, "screen count")
                rows.append(
                    dict(
                        case=case,
                        step=t["step"],
                        index=t["index"],
                        s=t["s"],
                        root_capture_plane_z_mm=station,
                        orientations=n,
                        right_hepatic_artery_surface_intersections=n - no_hit,
                        first_observed_intersection_counts=dict(hist),
                        not_rejected_not_a_pass=no_hit,
                    )
                )
    require(len(rows) == 4 * len(wanted), "blocked target coverage")
    data = dict(
        main_commit=MAIN,
        primary_candidate_count=sum(q["status"] == "CANDIDATE" for q in source["targets"]),
        primary_blocked_count=len(eligible) + len(unsupported),
        eligible_blockers=eligible,
        other_blockers_not_applicable_to_this_grid=unsupported,
        status=(
            "EXECUTED"
            if eligible
            else (
                "NOT_APPLICABLE_NO_ELIGIBLE_BLOCKED_TARGETS"
                if unsupported
                else "NOT_APPLICABLE_NO_BLOCKED_TARGETS"
            )
        ),
        tool="clip_applier",
        visual_sha256=ins.receipt["visual/clip_applier"]["sha256"],
        scope="Additional discrete test against right_hepatic_artery only. A positive intersection rejects that placement; a non-hit would NOT pass. Rows at different depths are distinct trials, not distinct directions. Angles may overlap primary grid.",
        grid={
            "azimuth_deg": "0:10:350",
            "toward_tangent_deg": [0, -12, 12, -38, 38, -50, 50],
            "roll_deg": "0:15:345",
            "tested_withdrawal_mm_and_closure": [[0, 0], [0, 1], [0, 0.5], [6, 0]],
        },
        target_depth_rows=rows,
        placement_trials=sum(q["orientations"] for q in rows),
        confirmed_surface_intersection_trials=sum(
            q["right_hepatic_artery_surface_intersections"] for q in rows
        ),
    )
    Path(out).write_text(js(data))
    if not rows:
        print(data["status"], "— no supplementary placements run.")
        return
    print(
        data["confirmed_surface_intersection_trials"],
        "of",
        data["placement_trials"],
        "have a triangle intersection.",
    )


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--repo", required=True)
    p.add_argument("--cache", required=True)
    p.add_argument("--results", required=True)
    p.add_argument("--out", required=True)
    a = p.parse_args()
    run(a.repo, a.cache, a.results, a.out)
