#!/usr/bin/env python3
"""Independent extension: one fixed full-hook orientation per complete same-face chain."""

import argparse, heapq, math, json
from pathlib import Path
import numpy as np
import fcl
from audit import candidates, load_case, js, csvtext, HOOK_REG
from geometry import MAIN, VHASH, Tool, Inputs, IDS, E, dig, gap, signed_points, require, patch_gap
from check import node_solids, solid

PRECISION = 0.025
LIMIT = 4096
FAT_STEP = 0.02
STANDBY = 120.0
BASE = Path(__file__).resolve().parent
ENDPOINT_FILES = {
    "results.json",
    "per_structure.csv",
    "orientation_search.csv",
    "independent_checks.json",
    "blocked_grid.json",
    "TARGETS.md",
}


def verify_unchanged(root=BASE):
    g = json.loads((BASE / "endpoint_goldens.json").read_text())
    require(
        g["main_commit"] == MAIN and set(g["sha256"]) == ENDPOINT_FILES,
        "wrong endpoint golden revision or scope",
    )
    for f, h in g["sha256"].items():
        require(
            dig((Path(root) / f).read_bytes()) == h, "new-pin endpoint checksum mismatch: " + f
        )
    return g["sha256"]


def bound(eval_at, length):
    """Distance to a fixed wall is length-Lipschitz in normalized chord parameter."""
    require(length > 0, "zero chord")
    v = {}

    def sample(t):
        if t not in v:
            v[t] = eval_at(t)
        return v[t][0]

    def lb(a, b):
        da, db = sample(a), sample(b)
        L = length * (b - a)
        require(abs(da - db) <= L + 2 * E, "sample violates fixed-rotation translation bound")
        return max(0.0, (da + db - L) / 2.0 - E)

    pq = [(lb(0.0, 0.5), 0.0, 0.5), (lb(0.5, 1.0), 0.5, 1.0)]
    heapq.heapify(pq)
    ix = min(v, key=lambda t: v[t][0])
    best = v[ix][0]
    while best > 0 and len(v) < LIMIT and (best + E - pq[0][0] > PRECISION or pq[0][0] <= E):
        _, a, b = heapq.heappop(pq)
        m = (a + b) / 2
        d = sample(m)
        if d < best:
            best, ix = d, m
        heapq.heappush(pq, (lb(a, m), a, m))
        heapq.heappush(pq, (lb(m, b), m, b))
        if b - a < 1e-10:
            break
    return dict(
        lower_mm=0.0 if best == 0 else pq[0][0],
        upper_mm=0.0 if best == 0 else best + E,
        observed_mm=best,
        witness_t=ix,
        component=v[ix][1],
        queries=len(v),
        intersection=best == 0,
    )


def fat_diagnostic(tool, R, a, b, mesh, obstacle):
    n = math.ceil(np.linalg.norm(b - a) / FAT_STEP)
    ts = np.linspace(0, 1, n + 1)
    pts = a + ts[:, None] * (b - a)
    sd = signed_points(mesh, pts)
    magnitudes = np.abs(sd)
    j = int(np.argmax(magnitudes))
    h = np.linalg.norm(b - a) / n
    max_patch_gap = 0.0
    contacts = 0
    firstgap = None
    # Sample actual indexed active patch, independently of the anchor-to-wall bound.
    for t, p in zip(ts, pts):
        tool.patch.setTransform(fcl.Transform(R, p))
        qr = fcl.DistanceResult()
        d = fcl.distance(tool.patch, obstacle, fcl.DistanceRequest(), qr)
        require(np.isfinite(d), "bad active patch distance")
        if d <= E:
            hit = fcl.collide(
                tool.patch,
                obstacle,
                fcl.CollisionRequest(num_max_contacts=1),
                fcl.CollisionResult(),
            )
            require(hit or d >= 0, "ambiguous patch-wall distance")
            d = 0.0 if hit else d
            contacts += bool(hit)
        if d > max_patch_gap:
            max_patch_gap = float(d)
            firstgap = float(t)
    return dict(
        samples=n + 1,
        max_spacing_mm=h,
        anchor_worst_abs_sample_mm=float(magnitudes[j]),
        anchor_worst_abs_upper_continuous_mm=float(magnitudes[j] + 0.5 * h + E),
        anchor_worst_sample_t=float(ts[j]),
        anchor_signed_range_sample_mm=[float(sd.min()), float(sd.max())],
        anchor_signed_positive_inside=True,
        active_patch_surface_intersection_samples=contacts,
        active_patch_max_observed_gap_mm=max_patch_gap,
        active_patch_max_gap_sample_t=firstgap,
        active_patch_gap_upper_continuous_mm=min(
            max_patch_gap + 0.5 * h + E, float(magnitudes[j] + 0.5 * h + E) + tool.patch_error
        ),
        continuous_contact_proved=False,
    )


def run(repo, cache, out, endpoints=BASE):
    goldens = verify_unchanged(endpoints)
    inp = Inputs(repo, cache)
    tool = Tool("hook", inp)
    solids = node_solids(tool, 0.0)
    cases = {c: load_case(inp, c) for c in ("case_001", "case_004")}
    records = []
    rows = []
    maxdiff = 0.0
    for case, (targets, meshes, obs) in cases.items():
        walls = {n: solid(n, meshes[n].vertices, meshes[n].faces) for n in sorted(IDS)}
        for face in ("front", "back"):
            stations = [x for x in targets if x["tool"] == "hook" and x["face"] == face]
            require(
                [x["index"] for x in stations] == list(range(6))
                and all(stations[j]["s"] < stations[j + 1]["s"] for j in range(5)),
                "missing/unordered face stations",
            )
            ps = [t["pos"] for t in stations]
            pool = []
            log = []
            for index, (R, tilt, az, roll, _) in enumerate(candidates(stations[0])):
                require(
                    np.max(abs(R.T @ R - np.eye(3))) < 1e-9 and np.linalg.det(R) > 0.999999,
                    "bad frame",
                )
                z = R[:, 2]
                entry = ps[0] - STANDBY * z
                sep = {
                    n: float(
                        np.min((meshes[n].vertices - ps[0]) @ z) - (tool.pose(0)[2] - STANDBY)
                    )
                    for n in sorted(IDS)
                }
                require(min(sep.values()) > E, "entry not on separated side")
                probes = (
                    [entry, ps[0] - 6 * z] + ps + [(a + b) / 2 for a, b in zip(ps[:-1], ps[1:])]
                )
                screen = min(gap(tool, 0, R, p, obs[n])[0] for p in probes for n in sorted(IDS))
                pool.append((-screen, index, R, tilt, az, roll, entry, sep))
                log.append(
                    dict(
                        index=index,
                        tilt_deg=tilt,
                        azimuth_deg=az,
                        roll_deg=roll,
                        coarse_min_mm=screen,
                        disposition=(
                            "sampled_intersection_or_unresolved" if screen <= E else "coarse_only"
                        ),
                    )
                )
            require(len(pool) == 36, "angular inventory")
            chosen = None
            fallback = None
            for score, index, R, tilt, az, roll, entry, sep in sorted(pool, key=lambda x: x[:2]):
                if -score <= E and fallback is not None:
                    continue
                segs = []
                for k, (a, b) in enumerate(zip([entry] + ps[:-1], ps)):
                    h = float(np.linalg.norm(b - a))
                    q = {
                        n: bound(lambda t, n=n: gap(tool, 0, R, a + t * (b - a), obs[n]), h)
                        for n in sorted(IDS)
                    }
                    segs.append(
                        dict(
                            kind="entry" if k == 0 else "same_face_link",
                            start_index=None if k == 0 else k - 1,
                            end_index=k,
                            s_start=None if k == 0 else stations[k - 1]["s"],
                            s_end=stations[k]["s"],
                            chord_length_mm=h,
                            critical=q,
                        )
                    )
                lo = min(v["lower_mm"] for seg in segs for v in seg["critical"].values())
                cand = (lo, index, R, tilt, az, roll, segs, entry, sep)
                log[index]["disposition"] = (
                    "continuous_positive" if lo > E else "continuous_reject_or_unresolved"
                )
                if fallback is None or lo > fallback[0]:
                    fallback = cand
                if lo > E:
                    chosen = cand
                    break
            lo, index, R, tilt, az, roll, segs, entry, sep = chosen or fallback
            selected = chosen is not None
            fat = meshes["hepatocystic_fat"]
            fat_ob = obs["hepatocystic_fat"]
            sd = signed_points(fat, ps)
            registrations = []
            for t, d in zip(stations, sd):
                pd, ph = patch_gap(tool, R, t["pos"], fat_ob)
                registrations.append(
                    dict(
                        index=t["index"],
                        s=t["s"],
                        active_rim_signed_inside_mm=float(d),
                        rim_registered=bool(abs(d) + tool.patch_error <= HOOK_REG),
                        finite_patch_surface_gap_mm=pd,
                        finite_patch_surface_intersection=ph,
                    )
                )
            for k, (seg, a, b) in enumerate(zip(segs, [entry] + ps[:-1], ps)):
                for n, r in seg["critical"].items():
                    pos = a + r["witness_t"] * (b - a)
                    mat = np.column_stack((R, pos))
                    md = min(
                        part.transform(mat).min_gap(walls[n], r["observed_mm"] + 1.0)
                        for part in solids.values()
                    )
                    err = abs(md - r["observed_mm"])
                    require(err < 2e-5, "independent solid min-gap mismatch")
                    maxdiff = max(maxdiff, err)
                    r["independent_solid_gap_at_witness_mm"] = float(md)
                    rows.append(
                        dict(
                            case=case,
                            face=face,
                            kind=seg["kind"],
                            start_index=seg["start_index"],
                            end_index=seg["end_index"],
                            s_start=seg["s_start"],
                            s_end=seg["s_end"],
                            critical=n,
                            lower_mm=r["lower_mm"],
                            upper_mm=r["upper_mm"],
                            witness_t=r["witness_t"],
                            nearest_component=r["component"],
                            whole_chain_critical_clearance_positive=selected,
                            all_six_authored_rims_registered=all(
                                x["rim_registered"] for x in registrations
                            ),
                            roll_deg=roll,
                            **dict(zip(("insertion_x", "insertion_y", "insertion_z"), R[:, 2]))
                        )
                    )
                if k:
                    seg["fat_wall_diagnostic"] = fat_diagnostic(
                        tool, R, a, b, meshes["hepatocystic_fat"], obs["hepatocystic_fat"]
                    )
            records.append(
                dict(
                    case=case,
                    face=face,
                    status=(
                        "POSITIVE_CRITICAL_CLEARANCE_CHAIN"
                        if selected
                        else "NO_POSITIVE_CHAIN_IN_TESTED_SET"
                    ),
                    all_six_authored_rims_registered=all(
                        x["rim_registered"] for x in registrations
                    ),
                    active_rim_registration_tolerance_mm=HOOK_REG,
                    station_contact=registrations,
                    continuous_therapeutic_contact_verified=False,
                    selected_index=index,
                    tilt_deg=tilt,
                    azimuth_deg=az,
                    roll_deg=roll,
                    insertion_direction=R[:, 2].tolist(),
                    axes_root_to_case_columns=R.T.tolist(),
                    standby_axis_separation_mm=sep,
                    start_to_end_station_order=[x["s"] for x in stations],
                    min_chain_including_entry_lower_mm=lo,
                    segments=segs,
                    search=log,
                )
            )
            print(case, face, index, roll, lo, flush=True)
    require(
        len(rows) == 120 and len([r for r in rows if r["kind"] == "same_face_link"]) == 100,
        "incomplete link structure coverage",
    )
    result = dict(
        main_commit=MAIN,
        canonical_hook_sha256=VHASH["hook"],
        active_rim_root_mm=tool.anchor.tolist(),
        eligible_patch_reference_error_mm=tool.patch_error,
        station_interpolation="piecewise linear between adjacent same-face active rim positions; fixed rotation per complete six-station chain",
        station_sequence_is_independent_of_original_selected_endpoint_frames=True,
        clearance_scope="all triangles of hook incl handle, shaft, neck and electrode vs actual five criticals; separate 120 mm axial entry; no cross-face transfer",
        length_unit="mm",
        clearance_numeric_guard_mm=E,
        bracket_goal_mm=PRECISION,
        clearance_queries_method="endpoint Lipschitz cones; all triangle points translate by the chord length per unit t",
        entry_retreat_mm=STANDBY,
        other_critical_link_rows=100,
        extra_entry_structure_rows=20,
        independent_checked_witnesses=len(rows),
        max_independent_gap_difference_mm=maxdiff,
        raw_anatomy_in_output=False,
        frozen_endpoint_artifacts=goldens,
        input_receipt=inp.receipt,
        chains=records,
    )
    dst = Path(out)
    dst.mkdir(parents=True, exist_ok=True)
    (dst / "hook_links.json").write_text(js(result))
    (dst / "hook_links.csv").write_text(csvtext(rows))
    verify_unchanged(endpoints)


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--repo", required=True)
    p.add_argument("--cache", required=True)
    p.add_argument("--out", required=True)
    p.add_argument(
        "--endpoints",
        default=BASE,
        help="base results from this pin; verify every golden before and after",
    )
    a = p.parse_args()
    run(a.repo, a.cache, a.out, a.endpoints)
