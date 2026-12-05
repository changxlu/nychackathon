"""Adversarial analytic fixtures; no instrument or anatomy payload needed."""

from bounds import *
import unittest


def box(c, h, R=None):
    return dict(
        center_m=(np.array(c) / 1000).tolist(),
        size_m=(np.array(h) / 500).tolist(),
        rotation_xyzw=([0, 0, 0, 1] if R is None else R.as_quat().tolist()),
    )


def check(case, r, truth, tol):
    case.assertLessEqual(r["numerical_lower_bound_mm"], truth + 1e-9)
    case.assertGreaterEqual(r["numerical_upper_bound_mm"], truth - 1e-9)
    case.assertLessEqual(
        r["numerical_upper_bound_mm"] - r["numerical_lower_bound_mm"], tol + 5e-7
    )


class Bounds(unittest.TestCase):
    def test_internal_missed_solid_even_if_every_visual_surface_point_is_covered(self):
        # SIX slabs here are a pathological verifier fixture only, not a delivered jaw.
        m = trimesh.creation.box(extents=[2, 2, 2])
        B = []
        for dim in range(3):
            for sign in (-1, 1):
                c = np.zeros(3)
                c[dim] = 0.8 * sign
                h = np.ones(3)
                h[dim] = 0.2
                B.append(box(c, h))
        r = underreach(m, B, 0.001)
        check(self, r, 0.6, 0.001)
        self.assertTrue(np.allclose(r["witness_jaw_local_mm"], 0, atol=1e-6))

    def test_excess_hidden_completely_inside_proxy(self):
        # All six box faces are on visual boundary, but filled internal cavity is 0.4 mm wrong.
        outer = trimesh.creation.box(extents=[2, 2, 2])
        inner = trimesh.creation.box(extents=[0.8, 0.8, 0.8])
        inner.invert()
        m = trimesh.util.concatenate([outer, inner])
        r = excess(m, [box([0, 0, 0], [1, 1, 1])], 0.022)
        check(self, r, 0.4, 0.022)

    def test_oriented_analytical_pair(self):
        # Two identical cubes shifted by length L; for a transverse shift in box axes
        # both directed maxima equal the norm of the translation (corner witness).
        rot = Rotation.from_euler("xyz", [23, -15, 52], degrees=True)
        trans = [3, -2, 5]
        m = trimesh.creation.box(extents=[2, 2, 2])
        T = np.eye(4)
        T[:3, :3] = rot.as_matrix()
        T[:3, 3] = trans
        m.apply_transform(T)
        off = rot.apply([0.35, -0.15, 0.12])
        B = [box(np.array(trans) + off, [1, 1, 1], rot)]
        truth = np.linalg.norm(off)
        check(self, underreach(m, B, 0.002), truth, 0.002)
        check(self, excess(m, B, 0.002), truth, 0.002)

    def test_box_seam_with_edge_extrema(self):
        m = trimesh.creation.box(extents=[2, 2, 2])
        B = [box([-0.8, 0, 0], [0.2, 1, 1]), box([0.8, 0, 0], [0.2, 1, 1])]
        check(self, underreach(m, B, 0.002), 0.6, 0.002)


if __name__ == "__main__":
    unittest.main(verbosity=2)
