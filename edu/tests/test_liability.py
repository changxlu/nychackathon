"""The liability estimate stays an estimate: read from the index, shown with ranges and limits."""
import unittest

from edu.reports import liability
from edu.reports.program import main as reports_main

DRAWS = 2_000
REF = {"index_mean": 70, "index_sd": 15, "max_sd_from_mean": 2, "basis": "[Assumption] test"}


def attempt(user, n, index):
    return {"user_id": user, "session_id": f"{user}_{n:02d}", "index": index, "at": f"2026-01-{n:02d}T10:00:00"}


COHORT = ([attempt("a", 1, 60.0), attempt("a", 2, 75.0)] + [attempt("b", 1, 80.0), attempt("b", 2, 80.0)] +
          [attempt("c", 1, 70.0)] + [attempt("d", 1, 80.0), attempt("d", 2, 65.0)])
report = lambda attempts=COHORT, **kw: liability.liability_report(attempts, reference=REF, draws=DRAWS, **kw)


class Liability(unittest.TestCase):
    def setUp(self):
        self.report = report()
        self.rows = {r["learner"]: r for r in self.report["rows"]}
        self.cost = lambda who, block="change_first_to_latest": self.rows[who][block]["total_cost_per_case_usd"]

    def test_a_higher_index_lowers_the_estimate_and_a_lower_one_raises_it(self):
        self.assertLess(self.cost("a")["p95"], 0)
        self.assertGreater(self.cost("d")["p5"], 0)
        self.assertEqual(self.cost("b"), {"median": 0.0, "p5": 0.0, "p95": 0.0})

    def test_a_learner_is_judged_on_their_own_index_not_on_the_others(self):
        alone = report([a for a in COHORT if a["user_id"] == "a"])["rows"][0]
        self.assertEqual(alone, self.rows["a"])

    def test_the_reference_average_gets_the_base_estimate(self):
        self.assertEqual(self.rows["c"]["estimate"], self.report["at_reference_mean"])

    def test_an_index_beyond_the_limit_is_read_at_the_limit_and_marked(self):
        far = report([attempt("x", 1, 5.0), attempt("y", 1, 40.0)])["rows"]
        self.assertEqual(far[0]["estimate"], far[1]["estimate"])
        self.assertEqual([r["index_beyond_limit"] for r in far], [True, False])

    def test_every_figure_carries_its_range(self):
        for row in self.report["rows"]:
            for block in (row["estimate"], row["change_first_to_latest"]):
                for metric in liability.METRICS:
                    self.assertLessEqual(block[metric]["p5"], block[metric]["median"])
                    self.assertLessEqual(block[metric]["median"], block[metric]["p95"])

    def test_attempts_without_an_index_are_counted_and_left_out(self):
        got = report(COHORT + [attempt("e", 1, None)])
        self.assertEqual((got["learners"], got["attempts_without_index"]), (4, 1))

    def test_same_input_gives_the_same_report(self):
        self.assertEqual(self.report, report(list(reversed(COHORT))))

    def test_report_says_what_it_is_not(self):
        text = liability.to_markdown(self.report)
        for phrase in ("Not a validated prediction", "not an individual's risk", "Not for clinical use", "[Assumption]"):
            self.assertIn(phrase, text)
        self.assertNotRegex(text.lower(), r"certif|cleared|premium discount")

    def test_reference_file_is_marked_an_assumption(self):
        self.assertIn("[Assumption]", liability.load_reference()["basis"])

    def test_command_runs_on_the_repo_sessions(self):
        self.assertEqual(reports_main(["liability", "--sessions", "sessions", "--out", "/dev/null"]), 0)


if __name__ == "__main__":
    unittest.main()
