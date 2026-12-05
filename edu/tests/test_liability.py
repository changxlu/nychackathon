"""The liability estimate stays an estimate: placed by cohort rank, shown with ranges and limits."""
import unittest

from edu.reports import liability
from edu.reports.program import main as reports_main

DRAWS = 2_000


def attempt(user, n, index):
    return {"user_id": user, "session_id": f"{user}_{n:02d}", "index": index, "at": f"2026-01-{n:02d}T10:00:00"}


COHORT = ([attempt("a", 1, 40.0), attempt("a", 2, 90.0)] + [attempt("b", 1, 70.0), attempt("b", 2, 70.0)] +
          [attempt("c", 1, 55.0)] + [attempt("d", 1, 80.0), attempt("d", 2, 45.0)])


class Liability(unittest.TestCase):
    def setUp(self):
        self.report = liability.liability_report(COHORT, draws=DRAWS)
        self.rows = {r["learner"]: r for r in self.report["rows"]}

    def test_fewer_than_four_learners_get_no_figure(self):
        report = liability.liability_report(COHORT[:5], draws=DRAWS)
        self.assertFalse(report["placed"])
        self.assertEqual(report["rows"], [])
        self.assertIn("No estimate", liability.to_markdown(report))

    def test_quarters_follow_the_latest_index(self):
        self.assertEqual({k: r["latest_quarter"] for k, r in self.rows.items()}, {"a": 4, "b": 3, "c": 2, "d": 1})

    def test_moving_up_lowers_the_estimate_and_moving_down_raises_it(self):
        cost = lambda who: self.rows[who]["change_first_to_latest"]["total_cost_per_case_usd"]
        self.assertEqual((self.rows["a"]["first_quarter"], self.rows["a"]["latest_quarter"]), (1, 4))
        self.assertLess(cost("a")["p95"], 0)
        self.assertGreater(cost("d")["p5"], 0)
        self.assertEqual(cost("b"), {"median": 0.0, "p5": 0.0, "p95": 0.0})

    def test_every_figure_carries_its_range(self):
        for row in self.report["rows"]:
            for block in (row["estimate"], row["change_first_to_latest"]):
                for metric in liability.METRICS:
                    self.assertLessEqual(block[metric]["p5"], block[metric]["median"])
                    self.assertLessEqual(block[metric]["median"], block[metric]["p95"])

    def test_attempts_without_an_index_are_counted_and_left_out(self):
        report = liability.liability_report(COHORT + [attempt("e", 1, None)], draws=DRAWS)
        self.assertEqual((report["learners"], report["attempts_without_index"]), (4, 1))

    def test_same_input_gives_the_same_report(self):
        self.assertEqual(self.report, liability.liability_report(list(reversed(COHORT)), draws=DRAWS))

    def test_report_says_what_it_is_not(self):
        text = liability.to_markdown(self.report)
        for phrase in ("Not a validated prediction", "not an individual's risk", "Not for clinical use", "assumption"):
            self.assertIn(phrase, text)
        self.assertNotRegex(text.lower(), r"certif|cleared|premium discount")

    def test_command_runs_on_the_repo_sessions(self):
        self.assertEqual(reports_main(["liability", "--sessions", "sessions", "--out", "/dev/null"]), 0)


if __name__ == "__main__":
    unittest.main()
