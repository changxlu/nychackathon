#!/usr/bin/env python3
"""Independent check of the shipped pose CSV: a second GLB reader and ray engine.
Run from package root: python geometry/check_csv_rays.py --visual ../grasper_closed.glb
Requires NumPy, trimesh and rtree. No v1 archive, source builders or output writes.
"""

import argparse, csv, hashlib, math
from pathlib import Path
import numpy as np
import trimesh
from trimesh.ray.ray_triangle import RayMeshIntersector
from trimesh.transformations import rotation_matrix


def check(visual_path, root):
    if (
        hashlib.sha256(visual_path.read_bytes()).hexdigest()
        != "742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e"
    ):
        raise ValueError("unrecognized visual input")
    visual = trimesh.load(visual_path, force="scene", process=False)
    proxy = trimesh.load(root / "proxy_reference.glb", force="scene", process=False)
    engines = {}
    for side in ["left", "right"]:
        group = trimesh.util.concatenate(
            [m for name, m in proxy.geometry.items() if name.startswith("px_" + side + "_")]
        )
        engines["proxy", side] = RayMeshIntersector(group)
        engines["visual", side] = RayMeshIntersector(visual.geometry["grasper_jaw_" + side])
    # Deliberately independent constants/order and implementation from the generator.
    names = ["distal", "heel", "mid_rail_xpos", "mid_rail_xneg"]
    stations = np.array(
        [[0, 0, 0.0224], [0, 0, 0.0041], [0.00168, 0, 0.0134], [-0.00168, 0, 0.0134]]
    )
    with (root / "geometry/pose_gaps.csv").open(newline="") as f:
        rows = list(csv.DictReader(f))
    if [float(r["per_jaw_deg"]) for r in rows] != [i * 0.25 for i in range(101)]:
        raise ValueError("wrong pose grid")
    errors = []
    for row in rows:
        angle = float(row["per_jaw_deg"])
        ys = {}
        for (kind, side), inter in engines.items():
            sign = 1 if side == "left" else -1
            R = rotation_matrix(math.radians(sign * angle), [1, 0, 0])[:3, :3]
            origins = stations @ R.T
            origins[:, 1] = 0.1 * sign
            dirs = np.tile([0, -sign, 0], (4, 1))
            # Unlike the export calculation: inverse-transform the rays, leave all triangles fixed.
            hits, ids, _ = inter.intersects_location(origins @ R, dirs @ R, multiple_hits=False)
            if len(set(ids)) != 4 or len(ids) != 4:
                raise ValueError("missing/ambiguous first hit")
            ys[kind, side] = (hits @ R.T)[np.argsort(ids), 1]
        for kind in ["proxy", "visual"]:
            gaps_mm = (ys[kind, "right"] - ys[kind, "left"]) * 1000
            errors.extend(
                abs(value - float(row[station + "_" + kind + "_gap_mm"]))
                for station, value in zip(names, gaps_mm)
            )
    worst = max(errors)
    if not np.isfinite(worst) or worst > 1e-8:
        raise ValueError(f"first-hit/CSV mismatch: {worst} mm")
    print(
        f"PASS: 1,616 first-hit rays; 808 gap cells; max difference from rounded CSV = {worst:.6g} mm."
    )


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--visual", type=Path, required=True)
    p.add_argument("--package", type=Path, default=Path(__file__).resolve().parents[1])
    args = p.parse_args()
    check(args.visual, args.package)
