#!/usr/bin/env python3
"""Independent read-only replay on full visuals; does not import fit_capsules or the distance BVH.
The replay cross-checks all vertices, witnesses and sampled travel, not the continuum upper-bound proof (README).
"""

import argparse, hashlib, json, math
from pathlib import Path
import numpy as np, trimesh
from scipy.spatial.transform import Rotation
from instrument_inputs import VISUAL, MEMBERS, lock


def verify(args):
    counts = {
        "tools": 0,
        "capsules": 0,
        "vertices_at_poses": 0,
        "confirmed_exterior_witnesses": 0,
        "random_volume_samples": 0,
    }
    largest = 0
    for t, (file, _, sha) in VISUAL.items():
        f = args.visual_root / t / file
        d = json.loads((args.fragments / (t + ".json")).read_text())
        s, descriptor, _ = lock(args.repo, t, f.read_bytes())
        assert s == d["visual_lock"]
        assert not d["runtime_enabled"] and d["tool_ids"] == descriptor["tool_ids"]
        counts["tools"] += 1
        scene = trimesh.load(f, process=False)
        parts = d["capsules"]
        assert [q["id"] for q in parts] == list(MEMBERS[t])
        for p in parts:
            counts["capsules"] += 1
            a, b = np.array(p["endpoints_root_closed_m"]) * 1000
            r = p["radius_m"] * 1000
            assert 0 < r < 10 and np.isfinite(a).all() and np.isfinite(b).all()
            v = []
            meshes = []
            ang = p["motion"]
            pivot = 0
            closed = opened = 0
            for suf in MEMBERS[t][p["id"]]:
                n = t + "_" + suf
                M, gn = scene.graph[n]
                m = scene.geometry[gn].copy()
                m.apply_transform(M)
                m.apply_scale(1000)
                spec = next((s for s in descriptor["jaws"] if s["node"] == n), None)
                if spec:
                    pivot = M[:3, 3] * 1000
                    closed, opened = spec["closed_deg"], spec["open_deg"]
                    m.vertices = (
                        Rotation.from_euler("x", closed, degrees=True).apply(m.vertices - pivot)
                        + pivot
                    )
                    assert (
                        ang["moving_node"] == n
                        and np.allclose(pivot, np.array(ang["pivot_root_m"]) * 1000, atol=1e-9)
                        and ang["closed_local_x_deg"] == closed
                        and ang["open_local_x_deg"] == opened
                    )
                    nodeEP = np.array(ang["closed_endpoints_in_authored_node_local_m"]) * 1000
                    assert (
                        np.max(
                            abs(
                                Rotation.from_euler("x", closed, degrees=True).apply(nodeEP)
                                + pivot
                                - [a, b]
                            )
                        )
                        < 1e-8
                    )
                else:
                    assert ang["kind"] == "rigid" and ang["moving_node"] is None
                v.append(m.vertices.copy())
                m.merge_vertices(merge_norm=True, merge_tex=True, digits_vertex=8)
                assert m.is_watertight
                meshes.append(m)
            vv = np.concatenate(v)
            for q in [0, 0.07, 0.24, 0.5, 0.68, 0.91, 1]:
                rot = Rotation.from_euler("x", q * (opened - closed), degrees=True)
                qv = rot.apply(vv - pivot) + pivot
                aa, bb = rot.apply(np.stack([a, b]) - pivot) + pivot
                u = bb - aa
                u /= np.linalg.norm(u)
                delta = qv - aa
                z = delta @ u
                dax = np.linalg.norm(
                    delta - np.clip(z, 0, np.linalg.norm(bb - aa))[:, None] * u, axis=1
                )
                counts["vertices_at_poses"] += len(vv)
                assert dax.max() <= r + 1e-9
                assert abs(dax.max() - p["enclosure"]["max_mesh_vertex_to_finite_axis_mm"]) < 1e-7
            lo = p["excess_slack"]["lower_bound_mm"]
            hi = p["excess_slack"]["upper_bound_mm"]
            assert (
                0.3 < lo <= hi
                and not p["passes_0p3_mm_enclosure_and_excess"]
                and not p["eligible_for_scoring"]
            )
            w = p["excess_slack"]["strongest_measured_witness"]
            witnesses = [(w["query_root_m"], w["nearest_triangle_distance_mm"])]
            for z in p["independent_lower_bounds"]:
                if "forced_point_root_m" not in z:
                    continue
                x = np.array(z["mesh_vertices_root_m"])
                f2 = z["coefficient_of_second"]
                mid = (1 - f2) * x[0] + f2 * x[1]
                assert np.allclose(mid, z["forced_point_root_m"], rtol=0, atol=1e-13)
                assert all(np.linalg.norm(vv - pp * 1000, axis=1).min() < 1e-8 for pp in x)
                witnesses.append((mid, z["lower_bound_mm"]))
            merged = trimesh.util.concatenate(meshes)
            for q, expected in witnesses:
                q = np.array(q)[None, :] * 1000
                _, ds, _ = trimesh.proximity.closest_point_naive(merged, q)
                assert abs(float(ds[0]) - expected) < 2e-6
                assert not any(m.contains(q)[0] for m in meshes)
                counts["confirmed_exterior_witnesses"] += 1
            # Independent volume coverage spot-check: points uniform in candidate segment prism and end balls (not used to certify bounds).
            rng = np.random.default_rng(1729)
            u = b - a
            u /= np.linalg.norm(u)
            v1 = np.cross(u, [0, 1, 0])
            v1 /= np.linalg.norm(v1)
            v2 = np.cross(u, v1)
            N = 120
            z = rng.random((N, 1))
            g = rng.random((N, 1)) * 2 * np.pi
            rho = r * np.sqrt(rng.random((N, 1)))
            pts = a + z * (b - a) + rho * (np.cos(g) * v1 + np.sin(g) * v2)
            ends = []
            for ep in (a, b):
                dirs = rng.normal(size=(N // 2, 3))
                dirs /= np.linalg.norm(dirs, axis=1)[:, None]
                ends.append(ep + dirs * r * rng.random((N // 2, 1)) ** (1 / 3))
            pts = np.vstack([pts, *ends])
            inside = np.logical_or.reduce([m.contains(pts) for m in meshes])
            _, di, _ = trimesh.proximity.closest_point(merged, pts)
            di[inside] = 0
            assert di.max() <= hi + 1e-6
            largest = max(largest, float(di.max()))
            counts["random_volume_samples"] += len(pts)
    print(
        json.dumps(
            {
                **counts,
                "largest_random_sample_mm": largest,
                "pass": True,
                "note": "Tests reproduce failed geometric gates; true does NOT accept proxies for contact.",
            },
            indent=2,
        )
    )


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Assertions required.")
    p = argparse.ArgumentParser()
    p.add_argument("--repo", type=Path, required=True)
    p.add_argument("--visual-root", type=Path, required=True)
    p.add_argument("--fragments", type=Path, required=True)
    verify(p.parse_args())
