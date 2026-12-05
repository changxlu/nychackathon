"""Synthetic-only regression fixtures, never require case data or Unity."""

import unittest
from unittest.mock import patch
from pathlib import Path
from tempfile import TemporaryDirectory
import hashlib
import numpy as np
import trimesh
from audit import FLIP, bounded, ports, pinned, segments
from geometry import Surface, at, blocked, cap_sdf, fitted, neck_caps, project, samples, segment_distance


def box(center=(0, 0, 0), length=10):
    m = trimesh.creation.box([length] * 3)
    m.apply_translation(center)
    return Surface(m)


class Geometry(unittest.TestCase):
    def test_solid_not_unsigned_or_vertex_distance(self):
        m = box()
        self.assertTrue(m.closed)
        np.testing.assert_allclose(m.signed([[0, 0, 0], [0, 0, 7], [5, 1, 1]]), [-5, 2, 0], atol=1e-8)
        openmesh = m.mesh.copy()
        openmesh.update_faces(np.arange(len(openmesh.faces) - 1))
        with self.assertRaises(ValueError):
            Surface(openmesh).signed([[1, 1, 1]])

    def test_face_gaps_and_segment_enclosure(self):
        m = box()
        self.assertAlmostEqual(m.face_gap(box((12, 0, 0))), 2)
        self.assertEqual(m.face_gap(box((7, 2, 1))), 0)
        # Endpoints and vertices alone miss a crossing / an entirely contained capsule.
        self.assertTrue(blocked(m, np.array([-8.0, 0, 0]), np.array([8.0, 0, 0]), 0.1))
        self.assertTrue(blocked(m, np.zeros(3), np.ones(3), 0.1))
        self.assertFalse(blocked(m, np.array([-8.0, 8, 0]), np.array([8.0, 8, 0]), 2.5))

    def test_capsule_give_is_not_mesh_give(self):
        chain = [(np.array([0.0, 0, 0]), np.array([0.0, 0, 8]), 5.0)]
        pt = np.array([[3.0, 0, 4]])
        self.assertEqual(cap_sdf(chain, pt)[0], -2)
        self.assertEqual(cap_sdf(chain, pt, 4)[0], 2)
        self.assertEqual(cap_sdf([(np.zeros(3), np.zeros(3), 5)], pt)[0], 0)

    def test_segment_distance_and_lipschitz_bound(self):
        a = np.array([-11.0, 0, 0])
        b = np.array([7.0, 0, 0])
        c = np.array([0.0, -2, 0])
        d = -c
        self.assertAlmostEqual(segment_distance(a, b, c, d), 0)
        self.assertAlmostEqual(segment_distance(a, b, a + [0, 4, 0], b + [0, 4, 0]), 4)
        self.assertAlmostEqual(segment_distance(a, a, c, c), np.linalg.norm(a - c))
        pts, e = samples(a, b, 0.7)
        w = box().signed(pts).min()
        self.assertLessEqual(w - e, -5)
        self.assertGreaterEqual(w, -5)

    def test_fit_tube_and_parameter_direction(self):
        r = 2.0
        x = np.arange(25.0)
        theta = np.arange(12) * np.pi / 6
        v = np.array(
            [[i, r * np.cos(t), r * np.sin(t)] for i in x for t in theta] + [[0, 0, 0], [24, 0, 0]]
        )
        line, rad = fitted(v, np.array([[28.0, 0, 0]]))
        self.assertEqual(len(line), 25)
        self.assertGreater(line[0, 0], line[-1, 0])
        self.assertAlmostEqual(rad, r * (300 / 302), places=6)
        np.testing.assert_allclose(at(line, 0.25), [18, 0, 0], atol=1e-6)
        np.testing.assert_allclose(
            project(np.array([[12, 3.0, 0]]), line)[1:], [[0.5], [3.0]], atol=1e-7
        )
        caps = neck_caps(v, np.array([28.0, 0, 0]))
        self.assertEqual(len(caps), 3)
        self.assertGreater(caps[-1][0][0], caps[0][0][0])
        self.assertTrue(all(r > 1 for _, _, r in caps))

    def test_branch_is_bounded_and_no_source_mutation(self):
        m = box().mesh
        v = m.vertices.copy()
        delta = np.ones(3)
        weights = np.linspace(0, 1, len(v))
        changed = bounded(m, delta, 5, weights)
        np.testing.assert_allclose(np.linalg.norm(changed.vertices - v, axis=1), 5 * weights)
        np.testing.assert_array_equal(v, m.vertices)
        np.testing.assert_array_equal(m.faces, changed.faces)
        for n in [-1, 5.0001, float("nan")]:
            with self.assertRaises(ValueError):
                bounded(m, delta, n)
        with self.assertRaises(ValueError):
            bounded(m, delta, 5, weights + 2)

    def test_axes_and_physical_tip_not_probe(self):
        np.testing.assert_array_equal(FLIP, [-1000, 1000, 1000])
        p = np.zeros(3)
        q = np.array([0.0, 0, 120])
        for typ, off, start in [("clip", 3, 100.5), ("cut", 4.8, 100.3)]:
            end, terminal, shaft, rear = segments(p, q, typ)
            np.testing.assert_allclose(end, [0, 0, 120 + off])
            self.assertAlmostEqual(np.linalg.norm(end - terminal), 25)
            np.testing.assert_allclose(shaft, [0, 0, start])
            np.testing.assert_allclose(rear, p)
        pp = ports(q, p, np.array([1.0, 0, 0]), np.array([0, 1.0, 0]))
        self.assertEqual(len(pp), 44)
        self.assertEqual(sum(side == "R" for side, _ in pp), 22)

    def test_fail_closed_on_pointer_wrong_bytes_and_link(self):
        names = ["a.glb"] + [f"{i}.json" for i in range(17)]
        payload = b"glTFtest"
        h = hashlib.sha256(payload).hexdigest()
        ptr = (
            f"version https://git-lfs.github.com/spec/v1\noid sha256:{h}\nsize {len(payload)}\n".encode()
        )

        def git(cmd, **kw):
            return (
                ("\n".join(names) + "\n").encode()
                if "ls-tree" in cmd
                else ptr if cmd[-1].endswith("a.glb") else b"{}"
            )

        with TemporaryDirectory() as tmp, patch("audit.subprocess.check_output", side_effect=git):
            d = Path(tmp)
            f = d / names[0]
            for n in names[1:]:
                (d / n).write_bytes(b"{}")
            for raw in (ptr, b"0" * len(payload)):
                f.write_bytes(raw)
                with self.assertRaisesRegex(ValueError, "unhydrated or not pinned"):
                    pinned(d)
            f.write_bytes(payload)
            self.assertEqual(len(pinned(d)), 18)
            f.unlink()
            f.symlink_to(d / names[1])
            with self.assertRaisesRegex(ValueError, "symlink"):
                pinned(d)


if __name__ == "__main__":
    unittest.main()
