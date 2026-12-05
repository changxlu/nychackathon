#!/usr/bin/env python3
"""Offline private case-space fixture. No network or LFS, no write to any case folder.
Optional --exact-dir contains case_001/ and/or case_004/ real GLBs. By default accepts
pinned GLBs already materialized beside the supplied centerlines. Missing real meshes
fall back to an explicitly marked reconstruction, never reported as exact.
"""

import argparse, math, struct
from pathlib import Path
import numpy as np, trimesh, fcl
from scipy.spatial import cKDTree
from check_geometry import ROOT, C, V, decode, digest, j, save

IDS = ["cystic_duct", "cystic_artery"]
SHA = {
    "case_001": [
        "129b58b118dd46869a7ce8fc4344215f12e442052ebae3de174d856fb96801ae",
        "c614f336776329df20be966d65df89c8d5bd667ee85e250cfc9fd6b62fe01e55",
        "3ab0668edcc57867328af6428d1f9271f8e2fcdd7e9fc163323cdd382251c9a7",
    ],
    "case_004": [
        "22709c6a748491c0a2eb875fd04d60d6eadafe4e36ec58110b42d36bca45beed",
        "0bf8a9221e684c6cccac6a0f59aa64a0855866f024d01de0651c9b179692db19",
        "93383e142d7b0f863ceea47f26fb4b85b58bd1993d00c43ec55f92008978bbf5",
    ],
}


def unit(v):
    return v / np.linalg.norm(v)


def rebuild(points, r):
    # Same 12-sided parallel-transport ring construction and cap order as pipeline/model_cystic.py:tube;
    # centerlines.json is rounded to 1 µm. Returned mm meshes are private ephemeral calculations only.
    t = np.gradient(points, axis=0)
    t = t / np.linalg.norm(t, axis=1)[:, None]
    n = np.cross(t[0], [0, 1.0, 0])
    a = np.arange(12) * math.tau / 12
    rings = []
    for c, v in zip(points, t):
        n = unit(n - v * np.dot(n, v))
        b = np.cross(v, n)
        rings.extend(c + r * (np.outer(np.cos(a), n) + np.outer(np.sin(a), b)))
    verts = np.vstack([rings, points[[0, -1]]])
    f = []
    ns = len(points)
    for i in range(ns - 1):
        for k in range(12):
            a = i * 12 + k
            b = i * 12 + (k + 1) % 12
            f.extend([[a, b, a + 12], [b, b + 12, a + 12]])
    for k in range(12):
        f.extend(
            [
                [ns * 12, (k + 1) % 12, k],
                [ns * 12 + 1, (ns - 1) * 12 + k, (ns - 1) * 12 + (k + 1) % 12],
            ]
        )
    m = trimesh.Trimesh(verts, f, process=False)
    assert m.is_volume
    return m


def body(m):
    b = fcl.BVHModel()
    b.beginModel(len(m.faces), len(m.vertices))
    b.addSubModel(
        np.ascontiguousarray(m.vertices), np.ascontiguousarray(m.faces, dtype=np.int32)
    )
    b.endModel()
    return fcl.CollisionObject(b)


def measure(a, b):
    res = fcl.DistanceResult()
    d = fcl.distance(a, b, fcl.DistanceRequest(enable_nearest_points=True), res)
    hit = fcl.collide(a, b, fcl.CollisionRequest(), fcl.CollisionResult())
    assert d >= 0
    return float(d), np.array(res.nearest_points), int(hit)


def cut_head(meshes):
    # At this ring the neck has an actual circumferential row. Keep distal surface + closed hull lid.
    neck = meshes["hook_neck"]
    z = neck.vertices[:, 2]
    f = neck.faces[(z[neck.faces] >= 330 - 3e-5).all(1)]
    v = neck.vertices.copy()
    ids = np.where(abs(z - 330) < 3e-5)[0]
    ids = ids[np.argsort(np.arctan2(v[ids, 1], v[ids, 0]))]
    center = v[ids].mean(0)
    vi = len(v)
    v = np.vstack((v, center))
    f = np.vstack((f, [[vi, ids[(k + 1) % len(ids)], ids[k]] for k in range(len(ids))]))
    m = trimesh.Trimesh(v, f, process=True)
    m.remove_unreferenced_vertices()
    assert m.is_volume
    return [m, meshes["hook_electrode"]]


def run(assets, exact_dir):
    _, M, _, o, _, _ = decode(ROOT / "hook.glb")
    head = cut_head(M)
    anchor = o["hook_active_tip"]
    results = {}
    for case, hsh in SHA.items():
        center = assets / case / "centerlines.json"
        assert digest(center) == hsh[0]
        meta = j(center)
        tubes = {r["id"]: r for r in meta["tubes"]}
        actual = []
        modes = []
        curves = []
        residual = []
        for k, name in enumerate(IDS):
            rec = tubes[name]
            pts = np.asarray(rec["points"]) * 1000
            curves.append(pts)
            assert pts.shape == (25, 3)
            rad = rec["radius_m"] * 1000
            assert abs(rad - [2, 1.25][k]) < 1e-12
            approx = rebuild(pts, rad)
            m = None
            candidates = ([exact_dir / case / (name + ".glb")] if exact_dir else []) + [
                assets / case / (name + ".glb")
            ]
            for p in candidates:
                if p.is_file() and p.read_bytes()[:4] == b"glTF":
                    assert digest(p) == hsh[k + 1], f"{case}/{name} hash mismatch"
                    m = trimesh.load(p, force="mesh", process=False)
                    m.apply_scale(1000)
                    m.merge_vertices(merge_tex=True, merge_norm=True)
                    assert m.is_volume
                    # Every reconstruction sample matched against actual exported vertices; diagnostic, not identity.
                    res = max(
                        cKDTree(m.vertices).query(approx.vertices)[0].max(),
                        cKDTree(approx.vertices).query(m.vertices)[0].max(),
                    )
                    residual.append(round(float(res), 6))
                    break
            if m is None:
                m = approx
                modes.append("reconstructed_rounded_centerline")
                residual.append(None)
            else:
                modes.append("exact_sha256_pinned_repo_glb")
            actual.append(m)
        assert modes[0] == modes[1], "mixed fidelity; provide both meshes or neither"
        bs = [body(m) for m in actual]
        gap, pts, hit = measure(*bs)
        assert not hit
        # Mesh nearest-pair segment is the gap X direction. Z is cross-gap and perpendicular to the
        # local duct tangent. Two signed transverse fixture axes; choose larger minimum static clearance.
        w = np.mean(pts, axis=0)
        x = unit(pts[1] - pts[0])
        near = np.argmin(np.linalg.norm(curves[0] - pts[0], axis=1))
        t = np.gradient(curves[0], axis=0)[near]
        z0 = unit(np.cross(x, t))
        options = []
        for sign in [1, -1]:
            z = sign * z0
            y = unit(np.cross(z, x))
            R = np.column_stack([x, y, z])
            assert abs(np.linalg.det(R) - 1) < 1e-9
            # Distal active rim sits at midpoint of the closest pair, never artificially widening tubes.
            T = np.eye(4)
            T[:3, :3] = R
            T[:3, 3] = w - R @ anchor
            distances = {}
            intersected = False
            enclosed = False
            for label, m in zip(("neck_from_330", "fixed_electrode"), head):
                m = m.copy()
                m.apply_transform(T)
                obj = body(m)
                pair = {}
                for idx, key in enumerate(IDS):
                    dis, _, collisions = measure(obj, bs[idx])
                    inside = bool(
                        actual[idx].contains([m.vertices[0]])[0]
                        or m.contains([actual[idx].vertices[0]])[0]
                    )
                    intersected |= bool(collisions)
                    enclosed |= inside
                    pair[key] = round(dis, 6)
                distances[label] = pair
            options.append(
                {
                    "transverse_axis_sign": sign,
                    "rotation_root_to_case_columns": R.round(9).tolist(),
                    "translation_root_to_case_mm": T[:3, 3].round(6).tolist(),
                    "distance_to_tube_mesh_mm": distances,
                    "surface_intersection": intersected,
                    "containment_without_surface_intersection": enclosed,
                    "min_mm": min(min(p.values()) for p in distances.values()),
                }
            )
        best = max(
            options,
            key=lambda p: (
                p["min_mm"]
                if not (
                    p["surface_intersection"]
                    or p["containment_without_surface_intersection"]
                )
                else -1
            ),
        )
        assert (
            best["min_mm"] > 0
            and not best["surface_intersection"]
            and not best["containment_without_surface_intersection"]
        )
        results[case] = {
            "geometry_fidelity": modes[0],
            "expected_sha256": dict(
                zip(["centerlines.json"] + [n + ".glb" for n in IDS], hsh)
            ),
            "reconstruction_to_actual_bidirectional_max_vertex_distance_mm": dict(
                zip(IDS, residual)
            ),
            "diameters_design_mm": [4, 2.5],
            "requested_parallel_wall_gap_mm": [4.9, 5.7][case == "case_004"],
            "centerline_sample_gap_minus_nominal_radii_mm": round(
                float(
                    np.linalg.norm(curves[0][:, None] - curves[1], axis=2).min() - 3.25
                ),
                6,
            ),
            "measured_nearest_surface_pair_mm": round(gap, 6),
            "gap_witness_points_case_mm": pts.round(6).tolist(),
            "active_rim_midpoint_case_mm": w.round(6).tolist(),
            "chosen_fixture": best,
            "alternate_fixture_minimum_mm": round(min(p["min_mm"] for p in options), 6),
        }
        print(case, modes, gap, best)
    return {
        "scope": "Two immutable teaching tubes only, one static pose per case. No anatomy meshes or imagery emitted. Not a path, collision margin, force, ablation, port, organ-access, Unity or clinical result. For closed connected surfaces, FCL triangle BVH verifies no intersection; one vertex per direction excludes containment in the disjoint case.",
        "fixture": "Each +X is the local actual (or reconstructed) nearest-wall direction. Align the active tip marker with the midpoint; +Z is perpendicular to local duct tangent and +X. Compare both directions; report larger minimum separation. Matrix rows are listed; its columns are the tool axes in case space. Coordinates in mm.",
        "model_sha256": digest(ROOT / "hook.glb"),
        "cases": results,
    }


if __name__ == "__main__":
    a = argparse.ArgumentParser()
    a.add_argument("--assets", type=Path, default=ROOT.parents[1])
    a.add_argument("--exact-dir", type=Path)
    a.add_argument("--output", type=Path, default=V / "case_fixtures.json")
    args = a.parse_args()
    save(args.output, run(args.assets, args.exact_dir))
