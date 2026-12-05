"""Contrast the full fixed group with the named shaft alone. No extra production shape is emitted."""

import argparse
from pathlib import Path
import numpy as np
from scipy.spatial import ConvexHull
import trimesh
from instrument_inputs import VISUAL, lock


def report(repo, visual_root):
    print("Secondary bound only -- not a substitute for any of the 11 whole-part fits. Units mm.")
    for t, (fn, *_) in VISUAL.items():
        path = visual_root / t / fn
        lock(repo, t, path.read_bytes())
        scene = trimesh.load(path, process=False)
        M, g = scene.graph[t + "_shaft"]
        mesh = scene.geometry[g].copy()
        mesh.apply_transform(M)
        mesh.apply_scale(1000.0)
        v = np.unique(mesh.vertices, axis=0)
        lo, hi = v[:, 2].min(), v[:, 2].max()
        ring = v[v[:, 2] == lo, :2]
        h = ConvexHull(ring)
        hxy = ring[h.vertices]
        edges = np.roll(hxy, -1, 0) - hxy
        u = np.c_[edges[:, 1], -edges[:, 0]]
        u /= np.linalg.norm(u, axis=1)[:, None]
        w = np.ptp(hxy @ u.T, axis=0).min() / 2
        R = np.linalg.norm(v[:, :2], axis=1).max()
        lb = np.hypot(R, w) - R - 2e-8
        if t == "clip_applier":
            print(
                f"{t}: named shaft includes collar and clevis features, NOT a plain prism. Flat proximal-end lower bound alone: {lb:.9f}."
            )
            continue
        # The end polygons coincide; all original faces bound their convex extrusion.
        assert np.unique(v[:, 2]).size == 2
        other = v[v[:, 2] == hi, :2]
        h1 = ConvexHull(other)
        assert np.array_equal(np.unique(hxy, axis=0), np.unique(other[h1.vertices], axis=0))
        assert abs(abs(mesh.volume) - h.volume * (hi - lo)) < 1e-7
        # Inset the axis ends by h_in = inscribed centered radius. Exact support gap <= r - h_in.
        a = min(-h.equations[:, -1] / np.linalg.norm(h.equations[:, :2], axis=1))
        r = np.hypot(R, a) + 1e-8
        ub = r - a + 2e-8
        print(
            f"{t}: bare straight prism length {hi-lo:.6f}, R {R:.9f}, origin inradius {a:.9f}; infimum over ANY enclosing capsule in [{lb:.9f}, {ub:.9f}]."
        )


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Assertions required")
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--repo", type=Path, required=True)
    p.add_argument("--visual-root", type=Path, required=True)
    a = p.parse_args()
    report(a.repo, a.visual_root)
