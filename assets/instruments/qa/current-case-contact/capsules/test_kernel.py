"""Analytic, reproducible sanity tests for distance oracle and global cover. No assets required."""

import tempfile
import numpy as np, trimesh
import fit_capsules as fc


def main():
    with tempfile.TemporaryDirectory() as td:
        fc.setup_backend(td)
        m = trimesh.creation.box([2, 2, 2])
        ts = fc.arr(m.triangles)
        rng = np.random.default_rng(20261205)
        q = rng.uniform(-3, 3, (15001, 3))
        q = np.r_[q, [[0, 0, 0], [1, 0, 0], [1, 1, 1], [0, 1, 0]]]
        n = len(m.faces)

        def boxdist(q, c):
            return np.linalg.norm(np.maximum(abs(q - c) - 1, 0), axis=1)

        for delta in (None, 0.6, 4.0):
            c = np.array([delta or 0, 0.117 if delta else 0, 0])
            t = ts if delta is None else fc.arr(np.r_[ts, ts + c])
            gs = np.ascontiguousarray(
                np.zeros(n) if delta is None else np.repeat([0, 1], n), dtype=np.int32
            )
            fc.DLL.setup(len(t), fc.ptr(t), fc.ptr(gs))
            d = fc.dist(q)
            dtrue = boxdist(q, 0) if delta is None else np.minimum(boxdist(q, 0), boxdist(q, c))
            assert np.max(abs(d - dtrue)) < 1e-10
        gs = np.zeros(n, np.int32)
        fc.DLL.setup(n, fc.ptr(ts), fc.ptr(gs))
        a = np.array([0.0, 0.0, -1])
        b = -a
        r = 2**0.5
        p = b + [0, 0, r]
        lb, w, bound = fc.volume_bound(a, b, r, r, p, eps=0.04)
        assert abs(lb - r) < 1e-9 and r <= bound["upper_bound_mm"] <= r + 0.04 + 1e-8
        print(
            f'PASS: {len(q)*3} interior/exterior analytic solid-union distances; analytic cube/capsule true {r:.10f} in [{lb:.10f}, {bound["upper_bound_mm"]:.10f}] mm; {bound["cells_evaluated"]} cover cells.'
        )


if __name__ == "__main__":
    main()
