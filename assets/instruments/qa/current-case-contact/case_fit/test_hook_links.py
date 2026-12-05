"""No case payloads in these tests. The integration test checks the numerical receipt."""

import json, unittest, tempfile
from pathlib import Path
import numpy as np
from geometry import E, IDS, MAIN
from hook_links import PRECISION, bound, verify_unchanged


class ContinuousHookTests(unittest.TestCase):
    def test_positive_between_coarse_nodes(self):
        q = bound(lambda t: (0.003 + abs(t - 0.237) * 4, "synthetic"), 4.0)
        self.assertGreater(q["lower_mm"], E)
        self.assertLessEqual(q["lower_mm"], 0.003)
        self.assertGreaterEqual(q["upper_mm"], 0.003)

    def test_crossing_between_clear_samples(self):
        q = bound(lambda t: (max(0.0, 4 * abs(t - 0.237) - 0.005), "synthetic"), 4.0)
        self.assertTrue(q["intersection"])
        self.assertEqual(q["lower_mm"], 0)
        self.assertNotIn(q["witness_t"], (0, 0.5, 1))

    def test_wrong_or_missing_endpoint_golden_rejected(self):
        with tempfile.TemporaryDirectory() as d:
            with self.assertRaises(FileNotFoundError):
                verify_unchanged(d)
            for n in (
                "results.json",
                "per_structure.csv",
                "orientation_search.csv",
                "independent_checks.json",
                "blocked_grid.json",
                "TARGETS.md",
            ):
                (Path(d) / n).write_text("foreign prior revision")
            with self.assertRaisesRegex(ValueError, "checksum mismatch"):
                verify_unchanged(d)

    def test_original_and_all_link_records(self):
        verify_unchanged()
        j = json.loads((Path(__file__).parent / "hook_links.json").read_text())
        self.assertEqual(
            {(x["case"], x["face"]) for x in j["chains"]},
            {(c, f) for c in ("case_001", "case_004") for f in ("front", "back")},
        )
        self.assertEqual(j["other_critical_link_rows"], 100)
        self.assertEqual(j["independent_checked_witnesses"], 120)
        self.assertEqual(j["main_commit"], MAIN)
        for chain in j["chains"]:
            self.assertEqual(len(chain["station_contact"]), 6)
            self.assertEqual(
                chain["all_six_authored_rims_registered"],
                all(x["rim_registered"] for x in chain["station_contact"]),
            )
            self.assertFalse(chain["continuous_therapeutic_contact_verified"])
            lo = []
            ss = chain["segments"]
            self.assertEqual(
                [(x["start_index"], x["end_index"]) for x in ss],
                [(None, 0), (0, 1), (1, 2), (2, 3), (3, 4), (4, 5)],
            )
            R = np.array(chain["axes_root_to_case_columns"]).T
            np.testing.assert_allclose(R.T @ R, np.eye(3), atol=1e-8)
            self.assertGreater(np.linalg.det(R), 0.99999999)
            self.assertEqual(len(chain["search"]), 36)
            self.assertGreater(min(chain["standby_axis_separation_mm"].values()), 0)
            for seg in ss:
                self.assertEqual(set(seg["critical"]), IDS)
                for v in seg["critical"].values():
                    self.assertLessEqual(v["lower_mm"], v["upper_mm"])
                    self.assertLessEqual(v["upper_mm"] - v["lower_mm"], PRECISION + 1e-8)
                    self.assertLessEqual(
                        abs(v["observed_mm"] - v["independent_solid_gap_at_witness_mm"]), 2e-5
                    )
                    lo.append(v["lower_mm"])
                if seg["kind"] == "same_face_link":
                    f = seg["fat_wall_diagnostic"]
                    self.assertFalse(f["continuous_contact_proved"])
                    self.assertLessEqual(
                        f["anchor_worst_abs_sample_mm"], f["anchor_worst_abs_upper_continuous_mm"]
                    )
                    self.assertLessEqual(f["max_spacing_mm"], 0.02000001)
                    self.assertLessEqual(
                        f["active_patch_max_observed_gap_mm"],
                        f["active_patch_gap_upper_continuous_mm"] + 1e-8,
                    )
            self.assertEqual(chain["status"] == "POSITIVE_CRITICAL_CLEARANCE_CHAIN", min(lo) > E)


if __name__ == "__main__":
    unittest.main()
