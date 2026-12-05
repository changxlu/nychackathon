"""Instructor view rows: built from the areas assessment, numbers only from code."""
import json
import unittest

from edu.reports.instructor import instructor_view
from edu.scorer.areas import assess
from edu.scorer.score import REPO

DRAWS = 2000


class InstructorViewTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.assessed = assess(REPO / "sessions" / "generated_chole.jsonl")
        cls.view = instructor_view(cls.assessed, draws=DRAWS)

    def section(self, title, view=None):
        return next(s for s in (view or self.view)["sections"] if s["title"] == title)

    def test_shape_is_text_rows(self):
        self.assertEqual(self.view["view"], "instructor")
        self.assertIn("Not for clinical use", self.view["notice"])
        for s in self.view["sections"]:
            self.assertTrue(s["rows"], s["title"])
            for row in s["rows"]:
                self.assertIsInstance(row["label"], str)
                self.assertIsInstance(row["value"], str)
        json.dumps(self.view)

    def test_index_is_the_scorers(self):
        row = self.section("Simulated performance index")["rows"][0]
        self.assertEqual(row["value"], f"{self.assessed['index']:g} of 100")

    def test_every_rubric_rule_is_listed(self):
        rubric = json.loads((REPO / "edu/data/rubrics/chole_cvs.json").read_text(encoding="utf-8"))
        rows = self.section("Rubric: sourced safety rules")["rows"]
        self.assertEqual([r["label"] for r in rows], [r["text"] for r in rubric["rules"]])
        self.assertTrue(all(r["value"] == "Followed" for r in rows))

    def test_broken_rule_is_marked(self):
        assessed = json.loads(json.dumps(self.assessed))
        for area in assessed["areas"]:
            for m in area["measures"]:
                if m["id"] == "rules_followed":
                    m["broken"] = ["cvs_before_clip_or_cut"]
        view = instructor_view(assessed, draws=DRAWS)
        rows = self.section("Rubric: sourced safety rules", view)["rows"]
        self.assertEqual([r["value"] for r in rows], ["Broken", "Followed"])
        self.assertIn("broken: 1 of 2", view["dex"])

    def test_untested_run_is_not_called_followed_or_failed(self):
        assessed = json.loads(json.dumps(self.assessed))
        assessed["benchmark_met"] = None
        for area in assessed["areas"]:
            for m in area["measures"]:
                if m["id"] == "rules_followed":
                    m["points"] = None
        view = instructor_view(assessed, draws=DRAWS)
        self.assertEqual({r["value"] for r in self.section("Rubric: sourced safety rules", view)["rows"]}, {"Not tested"})
        bench = self.section("Simulated performance index", view)["rows"][1]
        self.assertEqual((bench["value"], bench.get("flag")), ("not judged", None))

    def test_liability_carries_its_limits(self):
        s = self.section("Liability estimate")
        self.assertIn("not a basis for a premium", s["note"])
        self.assertTrue(s["rows"][0]["value"].startswith("$"))
        self.assertIn("[Assumption]", " ".join(r.get("note", "") for r in s["rows"]))
        self.assertEqual(s["rows"][-1]["value"], "practice")  # generated_chole is a practice attempt

    def test_lower_index_costs_more(self):
        low = json.loads(json.dumps(self.assessed))
        low["index"] = 50.0
        cost = lambda v: float(self.section("Liability estimate", v)["rows"][0]["value"].split(" ")[0][1:].replace(",", ""))
        self.assertGreater(cost(instructor_view(low, draws=DRAWS)), cost(self.view))

    def test_other_task_has_no_estimate(self):
        peg = json.loads(json.dumps(self.assessed))
        peg["task_id"] = "fls_peg_transfer"
        rows = self.section("Liability estimate", instructor_view(peg, draws=DRAWS))["rows"]
        self.assertEqual(rows[0]["value"], "not available")


if __name__ == "__main__":
    unittest.main()
