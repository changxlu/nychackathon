"""Smoothness (SPARC): matches the published definition, is reproducible, and never becomes a verdict."""
import json
import math
import unittest
from pathlib import Path

from edu.scorer import score_file
from edu.scorer.smoothness import SOURCE, _fft, motion, sparc, sparc_of_speed

REPO = Path(__file__).resolve().parents[2]
RATE = 30.0


def bell(seconds=5.0, width=0.5, ripple=0.0):
    ts = [i / RATE for i in range(int(seconds * RATE))]
    return [math.exp(-((t - seconds / 2) / width) ** 2) * (1 + ripple * math.sin(2 * math.pi * 4 * t)) ** 2 for t in ts]


def track(speed):
    """Points along x whose step-to-step speed is `speed`."""
    points, x = [(0.0, 0.0, 0.0, 0.0)], 0.0
    for i, v in enumerate(speed, 1):
        x += v / RATE
        points.append((i / RATE, x, 0.0, 0.0))
    return points


class Sparc(unittest.TestCase):
    def test_fft_matches_the_direct_sum(self):
        values = [math.sin(i) + 0.3 * i for i in range(16)]
        direct = [sum(v * complex(math.cos(2 * math.pi * k * n / 16), -math.sin(2 * math.pi * k * n / 16))
                      for n, v in enumerate(values)) for k in range(16)]
        for got, want in zip(_fft(values), direct):
            self.assertAlmostEqual(abs(got - want), 0.0, places=9)

    def test_values_match_the_reference_implementation(self):
        # Reference: the authors' sparc() in Python (numpy), same parameters, run on these profiles.
        self.assertAlmostEqual(sparc_of_speed(bell(), RATE), -1.4155, places=3)
        self.assertAlmostEqual(sparc_of_speed(bell(ripple=0.5), RATE), -2.5037, places=3)

    def test_jerkier_movement_scores_lower_and_scale_does_not_matter(self):
        smooth, jerky = sparc(track(bell()))[0], sparc(track(bell(ripple=0.5)))[0]
        self.assertLess(jerky, smooth)
        self.assertLess(smooth, 0)
        self.assertAlmostEqual(sparc(track([v * 7 for v in bell()]))[0], smooth, places=6)

    def test_cases_that_cannot_be_measured_say_why(self):
        self.assertEqual(sparc(track(bell())[:20]), (None, "too_few_samples"))
        self.assertEqual(sparc([(i / RATE, 0.1, 0.2, 0.3) for i in range(200)]), (None, "tool_did_not_move"))
        gappy = [p for i, p in enumerate(track(bell())) if i not in (70, 71, 72)]
        self.assertEqual(sparc(gappy), (None, "uneven_sample_rate"))


class InTheApp(unittest.TestCase):
    def test_reported_beside_the_score_and_never_in_it(self):
        from edu.app.server import make_server
        server = make_server(port=0, quiet=True)
        self.addCleanup(server.server_close)
        library = server.RequestHandlerClass.library
        detail, again = library.attempt("fake_peg"), library.attempt("fake_peg")
        self.assertEqual(detail["motion"], again["motion"])  # reproducible
        self.assertEqual(sorted(detail["motion"]["smoothness"]), ["grasper_L", "grasper_R"])
        for tool in detail["motion"]["smoothness"].values():
            self.assertLess(tool["sparc"], 0)
        self.assertIsNone(detail["motion"]["pass_line"])
        self.assertIn("doi.org/10.1186/s12984-015-0090-9", SOURCE)
        self.assertNotIn("motion", detail["score"])
        self.assertEqual(detail["score"], score_file(REPO / "sessions" / "fake_peg.jsonl",
                                                     overlay_log_path=REPO / "edu" / "fixtures" / "fake_peg.overlay.jsonl",
                                                     history_dir=REPO / "sessions"))

    def test_window_is_task_start_to_task_end(self):
        points = track(bell())
        inside = motion({"hook": points}, 0.0, 99.0)["smoothness"]["hook"]["sparc"]
        self.assertEqual(motion({"hook": points + [(900.0, 5.0, 5.0, 5.0)]}, 0.0, 99.0)["smoothness"]["hook"]["sparc"], inside)


if __name__ == "__main__":
    unittest.main()
