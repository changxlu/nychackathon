#!/usr/bin/env python3
"""Independent selected-pose Manifold3D gap / Boolean witnesses + structural and coverage checks."""

import argparse, csv, json
from collections import Counter
from pathlib import Path
import numpy as np
import manifold3d as md
from scipy.spatial.transform import Rotation
from geometry import Inputs, Tool, VHASH, IDS, MAIN, require, E, gap
import trimesh
from audit import load_case, js, candidates


def solid(p, v, f):
    vs, index = np.unique(v, axis=0, return_inverse=True)
    out = md.Manifold(
        md.Mesh64(np.ascontiguousarray(vs), np.ascontiguousarray(index[f], dtype=np.uint64))
    )
    require(out.status() == md.Error.NoError and out.volume() > 0, "not a solid: " + p)
    return out


def node_solids(tool, c):
    groups = {}
    for n, i, o, v, f, dv in tool.parts:
        if "_jaw_" in n:
            a = (7.5 * c if tool.name == "clip_applier" else -22 * (1 - c)) * (
                1 if n.endswith("left") else -1
            )
            v = Rotation.from_rotvec([np.deg2rad(a), 0, 0]).apply(v)
        elif dv is not None:
            v = v + c * dv
        groups.setdefault(n, []).append((v + o - tool.anchor, f))
    nodes = {}
    for n, pieces in groups.items():
        fs = []
        vs = []
        offset = 0
        for v, f in pieces:
            vs.append(v)
            fs.append(f + offset)
            offset += len(v)
        nodes[n] = solid(n, np.vstack(vs), np.vstack(fs))
    return nodes


def key(t):
    return t["case"], t["step"], int(t["index"]), t["face"]


def verify(repo, cache, indir, out):
    files = Path(indir)
    data = json.loads((files / "results.json").read_text())
    ct = list(csv.DictReader((files / "per_structure.csv").open()))
    ledger = list(csv.DictReader((files / "orientation_search.csv").open()))
    require(
        data["main_commit"] == MAIN and data["hook_station_interpolation_checked"] is False,
        "wrong scope",
    )
    ins = Inputs(repo, cache)
    tools = {n: Tool(n, ins) for n in VHASH}
    allcases = {c: load_case(ins, c) for c in ["case_001", "case_004"]}
    req = {key(t): t for ts, _, _ in allcases.values() for t in ts}
    bykey = {key(q): q for q in data["targets"]}
    require(
        len(bykey) == len(data["targets"]) == len(req) == 40 and set(bykey) == set(req),
        "target coverage mismatch",
    )
    require(
        len(ct) == 184 and len(set((key(x), x["other_critical"]) for x in ct)) == 184,
        "clearance rows",
    )
    tab = {(key(x), x["other_critical"]): x for x in ct}
    verified = []
    endpoints = []
    endpoint_maxdiff = 0.0
    maxdiff = 0.0
    maxwidth = 0.0
    ncoll = 0
    scache = {}
    tol = 2e-5
    search = Counter(key(x) for x in ledger)
    searchidx = {(key(x), int(x["candidate"])): x for x in ledger}
    require(ins.receipt == data["input_receipt"], "receipt mismatch")
    require(len(searchidx) == len(ledger), "duplicate search rows")
    anatomy = {
        c: {n: solid(n, m.vertices, m.faces) for n, m in meshes.items()}
        for c, (_, meshes, _) in allcases.items()
    }
    for k, q in bykey.items():
        t = req[k]
        tool = tools[t["tool"]]
        other = q["other_critical"]
        T = anatomy[q["case"]]
        require(
            set(other) == IDS - {t["intended"]} and q["s"] == t["s"] and q["tool"] == t["tool"],
            "wrong target bindings",
        )
        require(
            search[k] == q["orientation_count"]
            and searchidx[k, q["candidate_index"]]["disposition"]
            in ("certified_candidate", "detailed_reject_or_unresolved"),
            "orientation ledger",
        )
        require(
            q["status"] == "CANDIDATE"
            or not any(
                searchidx[k, j]["disposition"] == "not_fully_tested" for j in range(search[k])
            ),
            "failure without fully screened orientation set",
        )
        R = np.array(q["axes_root_to_case_columns"]).T
        require(
            np.max(np.abs(R.T @ R - np.eye(3))) < 2e-9
            and np.linalg.det(R) > 0.999999
            and np.allclose(R[:, 2], q["insertion_direction"]),
            "invalid orientation",
        )
        ck = list(candidates(t))
        if q["candidate_index"] >= len(ck):
            ck += list(candidates(t, True))
        require(
            np.max(np.abs(ck[q["candidate_index"]][0] - R)) < 1e-9,
            "recorded axis differs from reproduced candidate",
        )
        okay = q["engagement"]["registered"]
        ent = q["engagement"]
        checks = []
        if t["tool"] == "hook":
            mesh = allcases[q["case"]][1][t["intended"]]
            point = t["pos"][None, :]
            d = float(trimesh.proximity.closest_point_naive(mesh, point)[1][0])
            require(
                abs(d - ent["target_point_to_wall_mm"]) < 2e-7,
                "cross-checked rim-to-cover distance differs",
            )
            require(
                (d + tool.patch_error <= ent["rim_registration_tolerance_mm"])
                == ent["registered"],
                "rim gate failure",
            )
            if d > 0.002:
                require(
                    bool(mesh.contains(point)[0]) == (ent["target_point_signed_inside_mm"] > 0),
                    "fat inside/outside mismatch",
                )
        if t["tool"] != "hook":
            op = ent["open_entry_vs_intended"]
            okay = okay and op["lower_mm"] > E
            checks.append((t["intended"], op, "intended_open_only"))
            expected = (
                min(ent["closed_left_right_signed_inside_mm"]) > E
                and max(ent["open_left_right_signed_inside_mm"]) < -E
                and min(
                    ent["finite_slab_proximal_axial_reserve_mm"],
                    ent["finite_slab_distal_axial_reserve_mm"],
                    ent["center_inside_wall_depth_mm"],
                )
                > E
            )
            require(expected == ent["registered"], "engagement sign mismatch")
        for s, r in other.items():
            row = tab[k, s]
            require(
                row["status"] == q["status"]
                and abs(float(row["lower_mm"]) - r["lower_mm"]) < 1e-7
                and abs(float(row["upper_mm"]) - r["upper_mm"]) < 1e-7,
                "CSV mismatch",
            )
            okay = okay and r["lower_mm"] > E
            require(
                r["start_axial_separation_mm"] > 0
                and 0 <= r["lower_mm"] <= r["upper_mm"]
                and r["collision"] == (r["upper_mm"] == 0),
                "invalid bracket",
            )
            maxwidth = max(maxwidth, r["upper_mm"] - r["lower_mm"])
            checks.extend((s, p, "other_critical") for p in r["phases"])
        require(
            (q["status"] == "CANDIDATE") == bool(okay) == (not q["failure_reasons"]),
            "status ignores a gate",
        )
        for s, p, role in checks:
            # Test every phase's reported closest pose, independently of FCL and the branch-and-bound routine.
            c = p["closure"]
            w = p["withdrawal_mm"]
            id = (tool.name, c)
            if id not in scache:
                scache[id] = node_solids(tool, c)
            nodes = scache[id]
            mat = np.column_stack([R, t["pos"] - w * R[:, 2]])
            subject = nodes[p["component"]].transform(mat)
            obs = T[s]
            reported = p["sampled_mm"]
            limit = reported + 1.0
            check_gap = subject.min_gap(obs, limit)
            delta = abs(check_gap - reported)
            maxdiff = max(maxdiff, delta)
            require(
                delta < tol,
                f'{k} {s} {p["phase"]} alternate kernel disagrees: {check_gap} vs {reported}',
            )
            volume = float((subject ^ obs).volume()) if p["collision"] else 0.0
            require(
                not p["collision"] or volume > 1e-10,
                "zero clearance not confirmed as positive-volume overlap",
            )
            overlaps = {}
            if p["collision"]:
                for name, body in nodes.items():
                    v = float((body.transform(mat) ^ obs).volume())
                    if v > 1e-10:
                        overlaps[name] = v
            ncoll += int(p["collision"])
            verified.append(
                dict(
                    case=k[0],
                    step=k[1],
                    index=k[2],
                    face=k[3],
                    structure=s,
                    role=role,
                    phase=p["phase"],
                    closure=c,
                    withdrawal_mm=w,
                    component=p["component"],
                    fcl_gap_mm=reported,
                    manifold_gap_mm=check_gap,
                    component_overlap_at_witness_mm3=volume if p["collision"] else None,
                    all_intersecting_components_mm3=overlaps,
                )
            )
        # Publish explicit at-target open / half / closed values even when the interval already
        # failed at the shared open endpoint. The hook has just one fixed terminal pose.
        for c in ([0.0] if q["tool"] == "hook" else [0.0, 0.5, 1.0]):
            slot = (tool.name, c)
            if slot not in scache:
                scache[slot] = node_solids(tool, c)
            mat = np.column_stack([R, t["pos"]])
            nodes = scache[slot]
            for s in sorted(other):
                d, name = gap(tool, c, R, t["pos"], allcases[q["case"]][2][s])
                obs = T[s]
                subject = nodes[name].transform(mat)
                mg = subject.min_gap(obs, d + 1.0)
                delta = abs(d - mg)
                endpoint_maxdiff = max(endpoint_maxdiff, delta)
                require(delta < tol, f"{k} {s} terminal kernel mismatch")
                overlaps = {}
                if d == 0.0:
                    for n, part in nodes.items():
                        vol = float((part.transform(mat) ^ obs).volume())
                        if vol > 1e-10:
                            overlaps[n] = vol
                    require(overlaps, "terminal contact not verified as positive-volume overlap")
                endpoints.append(
                    dict(
                        case=k[0],
                        step=k[1],
                        index=k[2],
                        face=k[3],
                        status=q["status"],
                        structure=s,
                        pose=(
                            "fixed"
                            if q["tool"] == "hook"
                            else {0.0: "open", 0.5: "half", 1.0: "closed"}[c]
                        ),
                        closure=c,
                        component=name,
                        fcl_gap_mm=d,
                        manifold_gap_mm=mg,
                        all_intersecting_components_mm3=overlaps,
                    )
                )
    require(len(endpoints) == 312, "terminal pose coverage")
    info = dict(
        main_commit=MAIN,
        targets=len(bykey),
        candidate_targets=sum(q["status"] == "CANDIDATE" for q in bykey.values()),
        blocked_targets=sum(q["status"] != "CANDIDATE" for q in bykey.values()),
        other_structure_rows=len(ct),
        searched_orientations=len(ledger),
        selected_phase_witnesses=len(verified),
        positive_volume_phase_witnesses=ncoll,
        max_two_kernel_sample_gap_difference_mm=maxdiff,
        max_reported_other_interval_width_mm=maxwidth,
        comparison="Manifold3D min_gap to the FCL nearest named component at EACH selected phase witness (+positive-volume Boolean for all contacts); not a second global interval solver.",
        witnesses=verified,
        terminal_pose_witness_count=len(endpoints),
        terminal_max_two_kernel_gap_difference_mm=endpoint_maxdiff,
        terminal_poses=endpoints,
    )
    dest = Path(out)
    dest.write_text(js(info))
    print(
        json.dumps(
            {k: v for k, v in info.items() if k not in ("witnesses", "terminal_poses")}, indent=1
        )
    )


if __name__ == "__main__":
    a = argparse.ArgumentParser(description=__doc__)
    a.add_argument("--repo", required=True)
    a.add_argument("--cache", required=True)
    a.add_argument("--in-dir", required=True)
    a.add_argument("--out", required=True)
    p = a.parse_args()
    verify(p.repo, p.cache, p.in_dir, p.out)
