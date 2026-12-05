"""Five-area assessment, attempt history and the generated chole recordings."""
import json
import tempfile
import unittest
from pathlib import Path

from edu.reports.history import assess_with_history, learning
from edu.scorer import score_file
from edu.scorer.areas import AREAS, ScoringError, assess, load_benchmark
from edu.tools.make_chole_session import ATTEMPTS, write_series

REPO = Path(__file__).resolve().parents[2]
BENCH = REPO / "edu" / "data" / "benchmarks" / "chole_cvs.json"


class Series(unittest.TestCase):
    """One made-up learner's five generated attempts."""

    @classmethod
    def setUpClass(cls):
        cls._tmp = tempfile.TemporaryDirectory()
        cls.dir = Path(cls._tmp.name)
        write_series(cls.dir)
        cls.files = {p.stem: p for p in cls.dir.glob("*.jsonl") if not p.name.endswith(".overlay.jsonl")}
        cls.overlay = staticmethod(lambda sid, path: path.with_name(f"{sid}.overlay.jsonl"))
        cache = {}
        cls.found = {sid: assess_with_history(sid, cls.files, cls.overlay, cache) for sid in cls.files}

    @classmethod
    def tearDownClass(cls):
        cls._tmp.cleanup()

    def measure(self, sid, area, mid):
        rows = next(a for a in self.found[sid]["areas"] if a["id"] == area)["measures"]
        return next(m for m in rows if m["id"] == mid)

    def area(self, sid, area):
        return next(a for a in self.found[sid]["areas"] if a["id"] == area)

    def test_every_generated_attempt_is_a_complete_scoreable_run(self):
        self.assertEqual(sorted(self.files), sorted(a[0] for a in ATTEMPTS))
        for sid, path in self.files.items():
            score = score_file(path, overlay_log_path=self.overlay(sid, path))
            self.assertFalse([f for f in score["flags"] if f.startswith(("missing_step", "rule_broken"))], sid)
            self.assertIsNone(score["pass"], sid)  # no sourced limit in the task file, so still no pass line
            self.assertTrue(self.found[sid]["complete"], sid)

    def test_the_kept_recording_matches_the_generator(self):
        kept = REPO / "sessions" / "generated_chole.jsonl"
        self.assertEqual(kept.read_text(encoding="utf-8"), self.files["generated_chole"].read_text(encoding="utf-8"))
        self.assertEqual((REPO / "edu" / "fixtures" / "generated_chole.overlay.jsonl").read_text(encoding="utf-8"),
                         self.overlay("generated_chole", self.files["generated_chole"]).read_text(encoding="utf-8"))
        notes = json.loads((REPO / "edu" / "app" / "catalog.json").read_text(encoding="utf-8"))["attempt_notes"]
        self.assertIn("not a person's attempt", notes["generated_chole"])
        # A generated assessed attempt in sessions/ would be counted in the insurer report.
        self.assertFalse(list((REPO / "sessions").glob("generated_chole_assessed*")))

    def test_areas_name_related_acgme_subcompetencies_without_a_level(self):
        found = self.found["generated_chole"]
        self.assertIn("ACGME Surgery Milestones", found["framework"]["reference"])
        self.assertIn("Nothing here assigns", found["framework"]["notice"])
        self.assertTrue(all(a["relates_to"] for a in found["areas"]))
        self.assertNotIn("level", json.dumps([a["relates_to"] for a in found["areas"]]).lower())

    def test_each_cut_is_recorded_with_where_what_tool_and_why_and_is_not_scored(self):
        found = self.found["generated_chole"]["clips_and_cuts"]
        self.assertIn("not scored", found["notice"])
        cuts = [a for a in found["actions"] if a["kind"] == "cut"]
        self.assertEqual([c["structure"] for c in cuts], ["cystic_duct", "cystic_artery"])
        for cut in cuts:
            self.assertEqual((cut["tool"], cut["tool_as_named"]), ("scissors", True))
            self.assertTrue(0 < cut["where"]["along"] < 1)
            self.assertIs(cut["where"]["between_clips"], True)
            self.assertIs(cut["why"]["critical_view_complete"], True)
            self.assertIs(cut["why"]["pause_card"]["accepted"], True)
            self.assertEqual(len(cut["why"]["said_before"]), 1)  # only the words since the action before
            self.assertIn(cut["structure"].replace("_", " "), cut["why"]["said_before"][0]["text"])
        self.assertNotIn("points", json.dumps(found))

    def test_a_cut_with_the_wrong_tool_beside_the_clips_is_reported_as_such(self):
        with tempfile.TemporaryDirectory() as tmp:
            lines = [json.loads(line) for line in (REPO / "sessions" / "generated_chole.jsonl").read_text().splitlines()]
            cut = next(l for l in lines if l.get("event") == "cut:cystic_duct")
            far = json.loads((REPO / "assets/case_001/centerlines.json").read_text())["tubes"][0]["points"][-2]
            cut["tool"] = "hook"
            lines.insert(lines.index(cut), {"t": cut["t"], "tool": "hook", "pos": far, "rot": [0, 0, 0, 1], "jaw": 0,
                                            "contact": None, "force": None})
            path = Path(tmp) / "s.jsonl"
            path.write_text("".join(json.dumps(l) + "\n" for l in lines))
            first = next(a for a in assess(path)["clips_and_cuts"]["actions"] if a["kind"] == "cut")
        self.assertEqual((first["tool"], first["tool_as_named"]), ("hook", False))
        self.assertIs(first["where"]["between_clips"], False)
        self.assertEqual(first["where"]["clips_far_side"], 0)
        self.assertIsNone(first["why"]["said_before"])  # no overlay log: no words, and it says so
        self.assertIsNone(first["why"]["pause_card"])

    def test_a_cut_far_from_the_structure_gets_no_position(self):
        with tempfile.TemporaryDirectory() as tmp:
            lines = [json.loads(line) for line in (REPO / "sessions" / "generated_chole.jsonl").read_text().splitlines()]
            cut = next(l for l in lines if l.get("event") == "cut:cystic_duct")
            lines = [l for l in lines if not (l.get("tool") == "scissors" and "pos" in l and abs(l["t"] - cut["t"]) < 1)]
            path = Path(tmp) / "s.jsonl"
            path.write_text("".join(json.dumps(l) + "\n" for l in lines))
            first = next(a for a in assess(path)["clips_and_cuts"]["actions"] if a["kind"] == "cut")
        self.assertIsNone(first["where"]["along"])
        self.assertIsNone(first["where"]["between_clips"])
        self.assertIn("No position", first["where"]["why"])

    def test_same_files_give_the_same_assessment(self):  # also: the kept-between-calls path changes nothing
        again = assess_with_history("generated_chole_1", self.files, self.overlay)
        self.assertEqual(json.dumps(again, sort_keys=True), json.dumps(self.found["generated_chole_1"], sort_keys=True))

    def test_times_are_scored_against_the_published_references_only(self):
        slow = self.measure("generated_chole_1", "technical", "dissection_time_s")
        self.assertGreater(slow["value"], slow["reference"])
        self.assertEqual(slow["points"], round(slow["reference"] / slow["value"], 3))
        self.assertIn("sages2026", slow["source"])
        fast = self.measure("generated_chole", "technical", "dissection_time_s")
        self.assertEqual(fast["points"], 1.0)  # faster than the reference earns no extra
        for mid in ("path_m", "force_max_n", "sparc:hook"):
            row = self.measure("generated_chole", "technical", mid)
            self.assertIsNone(row["points"], mid)
            self.assertTrue(row["not_scored"], mid)

    def test_errors_are_counted_by_severity_and_shown_raw(self):
        self.assertEqual(self.measure("generated_chole_1", "safety", "errors_major")["value"], 1)  # bile duct
        self.assertEqual(self.measure("generated_chole_1", "safety", "errors_minor")["value"], 1)  # cystic artery
        self.assertIsNone(self.measure("generated_chole_1", "safety", "errors_major")["points"])
        self.assertEqual(self.measure("generated_chole_1", "safety", "rules_followed")["points"], 1.0)

    def test_decision_cards_feed_the_decision_area(self):
        self.assertEqual(self.measure("generated_chole_1", "decisions", "bailout_decision")["chosen"], "Call for help")
        self.assertEqual(self.measure("generated_chole_1", "decisions", "bailout_decision")["points"], 1.0)
        self.assertEqual(self.measure("generated_chole_2", "decisions", "pause_decision")["points"], 0.0)
        self.assertEqual(self.measure("generated_chole_2", "decisions", "pause_decision")["chosen"], "Not yet")
        self.assertIn("did not stall", self.measure("generated_chole", "decisions", "bailout_decision")["not_scored"])
        self.assertEqual(self.measure("generated_chole", "decisions", "pause_response_s")["value"], 4.0)
        # Assessed attempts show no cards (Contract 4), so the area is unscored, not zero.
        self.assertIsNone(self.area("generated_chole_assessed", "decisions")["points"])
        self.assertIn("switched off", self.measure("generated_chole_assessed", "decisions", "pause_decision")["not_scored"])

    def test_index_rests_only_on_areas_that_could_be_scored(self):
        for sid, found in self.found.items():
            scored = [a for a in found["areas"] if a["points"] is not None]
            self.assertEqual(found["scored_weight"], sum(a["weight"] for a in scored), sid)
            self.assertEqual(found["index"], round(100 * sum(a["points"] * a["weight"] for a in scored)
                                                   / found["scored_weight"], 1), sid)
            self.assertIn("Simulated", found["label"])
            self.assertIn("Not a pass line", found["notice"])
            self.assertIsNone(self.area(sid, "communication")["points"], sid)  # no published standard: raw only
        self.assertLess(self.found["generated_chole_1"]["index"], self.found["generated_chole"]["index"])

    def test_history_counts_attempts_to_the_benchmark_and_the_30_day_retest(self):
        self.assertEqual([r["session_id"] for r in self.found["generated_chole"]["history"]],
                         ["generated_chole_1", "generated_chole_2", "generated_chole", "generated_chole_30d"])
        self.assertEqual([self.found[s]["benchmark_met"] for s in ("generated_chole_1", "generated_chole_2",
                                                                     "generated_chole", "generated_chole_30d")],
                         [False, False, True, True])
        self.assertEqual(self.measure("generated_chole", "learning", "attempts_to_benchmark")["value"], 3)
        self.assertEqual(self.measure("generated_chole", "learning", "attempt_number")["value"], 3)
        kept = self.measure("generated_chole", "learning", "retained_30d")
        self.assertEqual((kept["value"], kept["points"], kept["retest"]), (True, 1.0, "generated_chole_30d"))
        later = self.measure("generated_chole", "learning", "retained_90d")
        self.assertIsNone(later["points"])
        self.assertIn("No attempt 90 days", later["not_scored"])

    def test_practice_and_assessed_histories_are_never_mixed(self):
        self.assertEqual([r["session_id"] for r in self.found["generated_chole_assessed"]["history"]],
                         ["generated_chole_assessed"])
        self.assertEqual(self.measure("generated_chole_assessed", "learning", "attempts")["value"], 1)

    def test_an_attempt_with_no_saved_start_time_is_left_out_of_the_order(self):
        rows = [{"session_id": "a", "at": "2026-01-01T00:00:00+00:00", "benchmark_met": True},
                {"session_id": "b", "at": None, "benchmark_met": True},
                {"session_id": "c", "at": "2026-02-05T00:00:00+00:00", "benchmark_met": False}]
        found = {m["id"]: m for m in learning(rows, "b")["measures"]}
        self.assertEqual(found["attempts"]["value"], 3)
        self.assertIn("no saved start time", found["attempts"]["note"])
        self.assertIsNone(found["attempt_number"]["value"])
        self.assertEqual((found["retained_30d"]["value"], found["retained_30d"]["points"]), (False, 0.0))

    def test_without_an_overlay_log_decisions_and_speech_are_unscored(self):
        found = assess(self.files["generated_chole"])
        area = {a["id"]: a for a in found["areas"]}
        self.assertIsNone(area["decisions"]["points"])
        self.assertIsNone(found["recorded_at"])
        self.assertEqual(found["scored_weight"], 60)


class Benchmark(unittest.TestCase):
    def test_every_reference_names_a_published_source_and_weights_add_up(self):
        bench = load_benchmark(BENCH)
        self.assertEqual(bench["weights"], {"technical": 30, "safety": 30, "decisions": 20, "communication": 10,
                                            "learning": 10})
        self.assertEqual(set(bench["weights"]), {a for a, _ in AREAS})
        for row in bench["step_times"]:
            self.assertIn("http", bench["sources"][row["source"]])
        self.assertIn("No published scale", bench["weights_basis"])
        self.assertIn("no published source", bench["points_basis"])

    def test_a_reference_without_a_source_is_refused(self):
        bad = json.loads(BENCH.read_text(encoding="utf-8"))
        bad["step_times"][0]["source"] = "nowhere"
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "chole_cvs.json"
            path.write_text(json.dumps(bad), encoding="utf-8")
            with self.assertRaises(ScoringError):
                load_benchmark(path)

    def test_a_task_with_no_benchmark_file_is_not_assessed(self):
        with self.assertRaises(ScoringError):
            assess(REPO / "sessions" / "fake_peg.jsonl")


if __name__ == "__main__":
    unittest.main()
