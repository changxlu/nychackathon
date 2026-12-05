"""Case-review figures (edu/app/review.py) are computed from the recording, never in the page."""
import unittest

from edu.app import review


class StepsTest(unittest.TestCase):
    def test_spans_run_from_the_previous_completion_and_flag_skipped_steps(self):
        events = [{"t": 0.0, "event": "task_start"}, {"t": 2.0, "event": "step_complete:a"},
                  {"t": 9.0, "event": "step_complete:c"}, {"t": 12.0, "event": "task_end"}]
        out = review.steps(["a", "b", "c"], events, 0.0, 12.0)
        self.assertEqual(out["done"], 2)
        self.assertEqual(out["rows"][0], {"id": "a", "done": True, "start": 0.0, "end": 2.0, "duration_s": 2.0,
                                          "earlier_steps_not_done": []})
        self.assertEqual(out["rows"][1], {"id": "b", "done": False})
        self.assertEqual(out["rows"][2]["duration_s"], 7.0)
        self.assertEqual(out["rows"][2]["earlier_steps_not_done"], ["b"])


    def test_a_run_scope_leaves_steps_out_without_counting_them_missing(self):
        events = [{"t": 0.0, "event": "task_start"}, {"t": 2.0, "event": "step_complete:a"},
                  {"t": 9.0, "event": "step_complete:c"}, {"t": 12.0, "event": "task_end"}]
        out = review.steps(["a", "b", "c"], events, 0.0, 12.0, not_in_run=("b",))
        self.assertEqual((out["done"], out["total"]), (2, 2))
        self.assertEqual(out["rows"][1], {"id": "b", "done": False, "in_run": False})
        self.assertEqual(out["rows"][2]["earlier_steps_not_done"], [])


class ToolsTest(unittest.TestCase):
    def test_path_contact_runs_and_gaps(self):
        paths = {"hook": [[0.0, 0, 0, 0, 1, None], [0.1, 0.01, 0, 0, 1, "liver"], [0.2, 0.02, 0, 0, 1, "liver"],
                          [0.3, 0.03, 0, 0, 1, "liver"], [2.0, 0.03, 0, 0, 1, None]]}
        (hook,) = review.tools(paths, 0.0, 2.0)
        self.assertAlmostEqual(hook["path_m"], 0.03)
        self.assertEqual(hook["contacts"], [[0.1, 0.3, "liver"]])  # the 1.7 s hole ends the run
        self.assertAlmostEqual(hook["contact_s"], 0.2)


class HistoryTest(unittest.TestCase):
    def row(self, sid, at, t, contacts, complete=True):
        return {"session_id": sid, "at": at, "mode": "practice", "time_s": t, "critical_contacts": contacts,
                "path_m": 1.0, "steps_done": 8 if complete else 5, "steps_total": 8, "complete": complete}

    def test_order_change_and_streak(self):
        rows = [self.row("s3", "2026-11-03T08:00", 200.0, 0), self.row("s1", "2026-11-01T08:00", 400.0, 2),
                self.row("s2", "2026-11-02T08:00", 300.0, 0, complete=False), self.row("x", None, 100.0, 0)]
        out = review.history(rows)
        self.assertEqual([r["session_id"] for r in out["rows"]], ["s1", "s2", "s3"])
        self.assertEqual(out["undated"], 1)
        self.assertEqual(out["summary"]["change_pct"], -50)  # incomplete s2 is not a first or latest
        self.assertEqual(out["no_contact_streak"], 2)

    def test_recorded_at_reads_the_unity_session_name(self):
        self.assertEqual(review.recorded_at("s_20261205_163324"), "2026-12-05T16:33")
        self.assertIsNone(review.recorded_at("generated_chole"))


if __name__ == "__main__":
    unittest.main()
