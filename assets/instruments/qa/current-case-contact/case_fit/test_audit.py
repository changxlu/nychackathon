"""Local synthetic regressions plus fail-closed pinned-input tests; no copied case geometry."""

import os, tempfile, unittest
from pathlib import Path
from types import SimpleNamespace
import numpy as np
import trimesh
from audit import MotionPath, engagement
from geometry import Inputs, signed_points
from blocked_grid import classify


class Analytic(MotionPath):
    def __init__(self, dist, lip=9.0):
        self.dist = dist
        self.tool = SimpleNamespace(moving=lip)
        self.hook = False

    def get(self, s, w, c):
        return self.dist(w, c), "analytic"


class TestAudit(unittest.TestCase):
    def test_translation_interior_contact(self):
        q = Analytic(lambda w, c: max(0.0, abs(w - 58.125) - 0.02)).phase("x", False)
        self.assertTrue(q["collision"])
        self.assertEqual(q["upper_mm"], 0)
        self.assertLess(abs(q["withdrawal_mm"] - 58.125), 0.020001)

    def test_translation_nonzero_minimum_is_enclosed(self):
        for w0 in [0.0, 23.287, 78.125, 120.0]:
            q = Analytic(lambda w, c: 0.007 + (abs(w - w0))).phase("x", False)
            self.assertGreater(q["lower_mm"], 0)
            self.assertLessEqual(q["lower_mm"], 0.007)
            self.assertGreaterEqual(q["upper_mm"], 0.007)
            self.assertLessEqual(q["upper_mm"] - q["lower_mm"], 0.1)

    def test_midstroke_collision(self):
        q = Analytic(lambda w, c: max(0.0, 8.9 * abs(c - 0.309) - 0.01)).phase("x", True)
        self.assertTrue(q["collision"])
        self.assertNotIn(q["closure"], (0, 0.5, 1))

    def test_hook_clear_space_is_not_target_contact(self):
        model = trimesh.creation.box((2, 2, 2))
        tool = SimpleNamespace(name="hook", patch_error=0.0)
        on = engagement({"pos": np.array([0.0, 0.0, 1.0])}, tool, np.eye(3), model)
        self.assertTrue(on["registered"])
        off = engagement({"pos": np.array([0.0, 0.0, 2.5])}, tool, np.eye(3), model)
        self.assertFalse(off["registered"])
        self.assertAlmostEqual(off["target_point_signed_inside_mm"], -1.5)

    def test_winding_and_distance(self):
        v = signed_points(
            trimesh.creation.box((2, 2, 2)),
            [np.zeros(3), np.array([2.0, 0, 0]), np.array([0.0, 0, 1.0])],
        )
        np.testing.assert_allclose(v, [1.0, -1.0, 0.0], atol=1e-12)

    def test_zero_and_variable_blocker_grid_dispatch(self):
        ok = {"status": "CANDIDATE"}
        common = dict(
            case="case_004",
            step="clip_artery",
            index=1,
            face="",
            tool="clip_applier",
            status="NO_QUALIFYING_PATH_IN_TESTED_SET",
            other_critical={"right_hepatic_artery": {"collision": True}},
        )
        self.assertEqual(classify([ok] * 40), ([], []))
        targets = [
            ok,
            common,
            dict(common, index=2),
            dict(common, step="divide_duct", tool="scissors"),
        ]
        yes, skipped = classify(targets)
        self.assertEqual(len(yes), 2)
        self.assertEqual(len(skipped), 1)
        with self.assertRaisesRegex(ValueError, "unknown primary status"):
            classify([{"status": "UNKNOWN"}])

    def test_missing_inputs_and_pointer_bytes_rejected(self):
        repo = (
            Path(os.environ["CASE_FIT_REPO"])
            if os.environ.get("CASE_FIT_REPO")
            else Path(__file__).resolve().parents[5]
        )
        case = "case_001"
        name = "right_hepatic_artery.glb"
        with tempfile.TemporaryDirectory() as d:
            i = Inputs(repo, d)
            with self.assertRaises(FileNotFoundError):
                i.mesh(case, name)
            f = Path(d) / "assets" / case / name
            f.parent.mkdir(parents=True)
            f.write_bytes(b"version https://git-lfs.github.com/spec/v1\n")
            with self.assertRaisesRegex(ValueError, "wrong LFS bytes"):
                i.mesh(case, name)


if __name__ == "__main__":
    unittest.main()
