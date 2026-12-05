"""Scorer tests. Run from the repo root:

    python -m unittest discover -s edu/tests -t .
"""
import json
import tempfile
import unittest
from pathlib import Path

from edu.scorer import ScoringError, entrustment_level, load_task, score_file
from edu.tools import make_fake_session

REPO = Path(__file__).resolve().parents[2]
PEG_TASK = REPO / "contracts" / "tasks" / "fls_peg_transfer.json"
OVERLAY = REPO / "edu" / "fixtures" / "fake_peg.overlay.jsonl"
FIXTURE_ASSETS = REPO / "edu" / "fixtures" / "assets"  # holds the placeholder case_999

HEADER = {"schema_version": 1, "session_id": "s_t", "user_id": "u_t", "task_id": "fls_peg_transfer",
          "case_id": "case_000", "mode": "practice"}
# A minimal complete attempt: 40 s, both steps done, no drops.
COMPLETE = [
    {"t": 0.0, "event": "task_start"},
    {"t": 20.0, "event": "step_complete:transfer_out"},
    {"t": 39.0, "event": "step_complete:transfer_back"},
    {"t": 40.0, "event": "task_end"},
]


def pose(t, tool="grasper_L", pos=(0.0, 0.0, 0.0), **extra):
    line = {"t": t, "tool": tool, "pos": list(pos), "rot": [0, 0, 0, 1], "jaw": 0.8, "contact": None, "force": None}
    line.update(extra)
    return line


class ScorerCase(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.tmp = Path(self._tmp.name)
        self.addCleanup(self._tmp.cleanup)

    def write(self, lines, name="s_t.jsonl", header=None, **header_changes):
        head = dict(header or HEADER, **header_changes)
        path = self.tmp / name
        body = sorted(lines, key=lambda line: line["t"])
        path.write_text("".join(json.dumps(line) + "\n" for line in [head] + body), encoding="utf-8")
        return path

    def score(self, lines, **header_changes):
        return score_file(self.write(lines, **header_changes), assets_dir=FIXTURE_ASSETS)


class FakeSessions(ScorerCase):
    def test_practice_session_matches_contract_example(self):
        result = score_file(REPO / "sessions" / "fake_peg.jsonl", overlay_log_path=OVERLAY)
        self.assertEqual(
            list(result),
            ["schema_version", "session_id", "task_id", "metrics", "mode", "assists", "quiz",
             "pass", "entrustment_level", "flags", "feedback"],
        )
        self.assertEqual(result["metrics"]["time_s"], 52.1)
        self.assertEqual(result["metrics"]["drops"], 0)
        self.assertEqual(result["assists"], 2)
        self.assertEqual(result["quiz"], {"asked": 3, "correct": 2})
        self.assertIs(result["pass"], False)  # 52.1 s is over the 48 s target
        self.assertEqual(result["flags"], [])

    def test_assessed_session_passes(self):
        result = score_file(REPO / "sessions" / "fake_peg_assessed.jsonl",
                            overlay_log_path=REPO / "edu" / "fixtures" / "fake_peg_assessed.overlay.jsonl")
        self.assertEqual(result["flags"], [])
        self.assertEqual(result["metrics"]["time_s"], 44.6)
        self.assertIs(result["pass"], True)
        self.assertEqual(result["assists"], 0)

    def test_rescoring_gives_identical_output(self):
        first = json.dumps(score_file(REPO / "sessions" / "fake_peg.jsonl", overlay_log_path=OVERLAY))
        second = json.dumps(score_file(REPO / "sessions" / "fake_peg.jsonl", overlay_log_path=OVERLAY))
        self.assertEqual(first, second)

    def test_committed_fake_files_match_the_generator(self):
        for rel, build in make_fake_session.SESSIONS.items():
            self.assertEqual((REPO / rel).read_text(encoding="utf-8"), make_fake_session.to_jsonl(build()), rel)


class Metrics(ScorerCase):
    def test_path_length_is_summed_per_tool_inside_the_task_window(self):
        lines = COMPLETE + [
            pose(-1.0, pos=(9, 9, 9)),            # before task_start: ignored
            pose(1.0, pos=(0, 0, 0)),             # first pose is not at t=0
            pose(2.0, pos=(0.03, 0.04, 0)),       # 0.05 m
            pose(3.0, pos=(0.03, 0.04, 0.12)),    # 0.12 m
            pose(1.0, tool="grasper_R", pos=(1, 1, 1)),
            pose(2.0, tool="grasper_R", pos=(1, 1.2, 1)),  # 0.2 m, not joined to grasper_L
            pose(41.0, pos=(5, 5, 5)),            # after task_end: ignored
        ]
        self.assertEqual(self.score(lines)["metrics"]["path_m"], 0.37)

    def test_time_runs_from_task_start_to_task_end(self):
        self.assertEqual(self.score(COMPLETE)["metrics"]["time_s"], 40.0)

    def test_a_drop_fails_the_attempt(self):
        result = self.score(COMPLETE + [{"t": 12.0, "event": "drop", "tool": "grasper_L"}])
        self.assertEqual(result["metrics"]["drops"], 1)
        self.assertIs(result["pass"], False)
        self.assertIn("over_max:drops", result["flags"])

    def test_null_force_is_fine_and_numeric_force_is_accepted(self):
        result = self.score(COMPLETE + [pose(1.0), pose(2.0, force=1.2)])
        self.assertIs(result["pass"], True)


class Completeness(ScorerCase):
    def test_no_task_end_is_incomplete_and_never_passes(self):
        result = self.score(COMPLETE[:-1] + [pose(39.5)])
        self.assertIs(result["pass"], False)
        self.assertIn("no_task_end", result["flags"])

    def test_missing_step_never_passes(self):
        result = self.score([COMPLETE[0], COMPLETE[1], COMPLETE[3]])
        self.assertIs(result["pass"], False)
        self.assertIn("missing_step:transfer_back", result["flags"])

    def test_line_cut_short_by_a_crash_is_tolerated_and_flagged(self):
        path = self.write(COMPLETE)
        with open(path, "a", encoding="utf-8") as fh:
            fh.write('{"t":40.03,"tool":"grasper_L","pos":[0.0,0.')
        result = score_file(path)
        self.assertIn("truncated_last_line", result["flags"])
        self.assertEqual(result["metrics"]["time_s"], 40.0)

    def test_broken_line_in_the_middle_is_an_error(self):
        path = self.write(COMPLETE)
        text = path.read_text(encoding="utf-8").splitlines()
        text.insert(2, "{not json")
        path.write_text("\n".join(text) + "\n", encoding="utf-8")
        with self.assertRaises(ScoringError):
            score_file(path)


class FailLoudly(ScorerCase):
    def assertRejected(self, lines, text, **header_changes):
        with self.assertRaises(ScoringError) as caught:
            self.score(lines, **header_changes)
        self.assertIn(text, str(caught.exception))

    def test_unknown_structure_in_contact(self):
        self.assertRejected(COMPLETE + [pose(1.0, contact="cystic_ductt")], "cystic_ductt", case_id="case_999")

    def test_structure_from_the_case_manifest_is_accepted(self):
        result = self.score(COMPLETE + [pose(1.0, contact="cystic_duct"),
                                        {"t": 1.1, "event": "critical_contact:cystic_duct", "tool": "hook"}],
                            case_id="case_999")
        self.assertEqual(result["metrics"]["critical_contacts"], 1)

    def test_structure_is_unknown_without_its_case(self):
        self.assertRejected(COMPLETE + [pose(1.0, contact="cystic_duct")], "unknown structure")

    def test_id_register_does_not_add_structures_to_a_case(self):
        contracts = self.tmp / "contracts"
        (contracts / "tasks").mkdir(parents=True)
        (contracts / "tasks" / "fls_peg_transfer.json").write_text(PEG_TASK.read_text())
        (contracts / "ids.json").write_text(json.dumps({"schema_version": 1, "structures": ["cystic_duct"]}))
        with self.assertRaises(ScoringError) as caught:
            score_file(self.write(COMPLETE + [pose(1.0, contact="cystic_duct")]), contracts_dir=contracts,
                       assets_dir=FIXTURE_ASSETS)
        self.assertIn("unknown structure", str(caught.exception))

    def test_unknown_event(self):
        self.assertRejected(COMPLETE + [{"t": 5.0, "event": "fumble"}], "unknown event")

    def test_unknown_tool(self):
        self.assertRejected(COMPLETE + [pose(1.0, tool="grasper_left")], "unknown tool")

    def test_unknown_step(self):
        self.assertRejected(COMPLETE + [{"t": 5.0, "event": "step_complete:transfer_sideways"}], "unknown step")

    def test_wrong_task_file_for_the_session(self):
        with self.assertRaises(ScoringError) as caught:
            score_file(self.write(COMPLETE, task_id="chole_cvs"), load_task(PEG_TASK))
        self.assertIn("task file is 'fls_peg_transfer'", str(caught.exception))

    def test_session_for_a_task_with_no_task_file(self):
        self.assertRejected(COMPLETE, "no task file", task_id="fls_pattern_cut")

    def test_wrong_schema_version(self):
        for bad in (2, "1", 1.0, True):
            with self.assertRaises(ScoringError, msg=repr(bad)):
                score_file(self.write(COMPLETE, schema_version=bad), load_task(PEG_TASK))

    def test_case_that_does_not_exist(self):
        self.assertRejected(COMPLETE, "no manifest for case", case_id="case_404")

    def test_case_id_cannot_point_outside_the_assets_folder(self):
        self.assertRejected(COMPLETE, "is not a case ID", case_id="../assets/case_999")

    def test_null_case_id_is_rejected(self):
        self.assertRejected(COMPLETE, "is not a case ID", case_id=None)

    def test_bad_rot_jaw_and_quiz_choice_are_rejected(self):
        self.assertRejected(COMPLETE + [pose(1.0, rot="nope")], "'rot'")
        self.assertRejected(COMPLETE + [pose(1.0, jaw="open")], "'jaw'")
        self.assertRejected(COMPLETE + [{"t": 5.0, "event": "overlay_answer", "id": "q_1", "choice": True}], "overlay_answer")

    def test_incomplete_pose_lines_and_time_going_backwards_are_flagged(self):
        result = self.score(COMPLETE + [{"t": 1.0, "tool": "grasper_L", "pos": [0, 0, 0]}])
        self.assertIn("pose_missing_fields", result["flags"])
        path = self.write(COMPLETE)
        with open(path, "a", encoding="utf-8") as fh:
            fh.write(json.dumps(pose(3.0)) + "\n")  # after task_end at 40 s, so t goes backwards
        self.assertIn("time_out_of_order", score_file(path)["flags"])

    def test_events_after_task_end_are_flagged(self):
        result = self.score(COMPLETE + [{"t": 45.0, "event": "drop"}])
        self.assertEqual(result["metrics"]["drops"], 0)
        self.assertIn("events_outside_task_window", result["flags"])


class BadFiles(ScorerCase):
    """Every unreadable input ends as exit code 2 with a message, never a traceback."""

    def run_cli(self, *args):
        from edu.scorer.score import main
        import contextlib, io
        err = io.StringIO()
        with contextlib.redirect_stderr(err), contextlib.redirect_stdout(io.StringIO()):
            code = main([str(a) for a in args])
        return code, err.getvalue()

    def test_unreadable_inputs_exit_2(self):
        good = self.write(COMPLETE)
        junk = self.tmp / "junk.json"; junk.write_text("{not json", encoding="utf-8")
        binary = self.tmp / "binary.jsonl"; binary.write_bytes(b"\xff\xfe\x00bad")
        null_metric = self.tmp / "null.json"
        null_metric.write_text(json.dumps({"schema_version": 1, "task_id": "fls_peg_transfer",
                                           "steps": ["transfer_out", "transfer_back"], "metrics": {"time_s": None}}))
        not_object = self.tmp / "list.jsonl"; not_object.write_text("[1, 2]\n", encoding="utf-8")
        cases = {
            "bad JSON in --task": (good, "--task", junk),
            "null metric spec": (good, "--task", null_metric),
            "bad JSON in overlay log": (good, "--overlay-log", junk),
            "non-object line in overlay log": (good, "--overlay-log", not_object),
            "non-UTF-8 session": (binary,),
            "directory as session": (self.tmp,),
            "missing session": (self.tmp / "nope.jsonl",),
            "missing history folder": (good, "--history", self.tmp / "nope"),
        }
        for name, args in cases.items():
            code, message = self.run_cli(*args)
            self.assertEqual(code, 2, name)
            self.assertTrue(message.startswith("scorer: "), name)

    def test_bad_manifest_exits_2(self):
        assets = self.tmp / "assets"
        (assets / "case_001").mkdir(parents=True)
        for content in ("{not json", json.dumps({"structures": [{"mesh": "x.glb"}]})):
            (assets / "case_001" / "manifest.json").write_text(content, encoding="utf-8")
            code, message = self.run_cli(self.write(COMPLETE, case_id="case_001"), "--assets", assets)
            self.assertEqual(code, 2, content)

    def test_one_unreadable_history_file_is_skipped_not_fatal(self):
        history = self.tmp / "history"; history.mkdir()
        (history / "broken.jsonl").write_bytes(b"\xff\xfe\x00bad")
        result = score_file(self.write(COMPLETE), history_dir=history)
        self.assertIn("history_skipped:broken.jsonl", result["flags"])

    def test_task_id_cannot_be_a_path(self):
        outside = self.tmp / "evil.json"
        outside.write_text(json.dumps({"schema_version": 1, "task_id": "x", "steps": [], "metrics": {}}))
        code, message = self.run_cli(self.write(COMPLETE, task_id="../../../../../../../../" + str(outside)[1:-5]))
        self.assertEqual(code, 2)
        self.assertIn("is not a task ID", message)

    def test_malformed_lines_and_files_never_raise_a_traceback(self):
        huge = COMPLETE[:3] + [{"t": 39.5, "tool": "grasper_L", "pos": [1e308, 0, 0]},
                               {"t": 39.6, "tool": "grasper_L", "pos": [-1e308, 0, 0]}, COMPLETE[3]]
        lines = {
            "tool as a list": COMPLETE + [{"t": 1.0, "tool": [1], "pos": [0, 0, 0]}],
            "contact as an object": COMPLETE + [pose(1.0, contact={})],
            "event with empty argument": COMPLETE + [{"t": 1.0, "event": "task_start:"}],
            "event and pose in one line": COMPLETE + [dict(pose(1.0), event="drop")],
            "positions too large to add": huge,
        }
        for name, body in lines.items():
            code, message = self.run_cli(self.write(body))
            self.assertEqual(code, 2, name)
            self.assertTrue(message.startswith("scorer: "), name)
        contracts = self.tmp / "contracts"
        (contracts / "tasks").mkdir(parents=True)
        (contracts / "tasks" / "fls_peg_transfer.json").write_text(PEG_TASK.read_text())
        (contracts / "ids.json").write_text('{"tools": 5}')
        self.assertEqual(self.run_cli(self.write(COMPLETE), "--contracts", contracts)[0], 2)
        self.assertEqual(self.run_cli(self.write(COMPLETE), "--out", self.tmp)[0], 2)

    def test_source_must_be_text(self):
        task = self.tmp / "t.json"
        for bad in (None, False, [], 0):
            task.write_text(json.dumps({"schema_version": 1, "task_id": "fls_peg_transfer",
                                        "steps": ["transfer_out", "transfer_back"],
                                        "metrics": {"time_s": {"target": 48, "source": bad}}}))
            self.assertEqual(self.run_cli(self.write(COMPLETE), "--task", task)[0], 2, repr(bad))

    def test_overlay_log_session_line_is_checked(self):
        log = self.tmp / "o.jsonl"
        log.write_text('{"schema_version":2,"session_id":"s_t"}\n')
        self.assertEqual(self.run_cli(self.write(COMPLETE), "--overlay-log", log)[0], 2)
        log.write_text('{"schema_version":1,"session_id":"s_t"}\n{"schema_version":1,"session_id":"other"}\n')
        self.assertEqual(self.run_cli(self.write(COMPLETE), "--overlay-log", log)[0], 2)

    def test_one_malformed_neighbour_does_not_break_history(self):
        history = self.tmp / "history"; history.mkdir()
        bad = dict(HEADER, session_id="bad")
        (history / "bad.jsonl").write_text(json.dumps(bad) + '\n{"t":0,"event":"task_start"}\n{"t":1,"tool":[1],"pos":[0,0,0]}\n')
        result = score_file(self.write(COMPLETE), history_dir=history)
        self.assertIn("history_skipped:bad.jsonl", result["flags"])

    def test_complete_garbage_last_line_is_an_error_not_a_truncation(self):
        path = self.write(COMPLETE)
        with open(path, "a", encoding="utf-8") as fh:
            fh.write("garbage line\n")
        with self.assertRaises(ScoringError):
            score_file(path)


class Honesty(ScorerCase):
    def task_file(self, metrics):
        path = self.tmp / "task.json"
        path.write_text(json.dumps({"schema_version": 1, "task_id": "fls_peg_transfer",
                                    "steps": ["transfer_out", "transfer_back"], "metrics": metrics}))
        return path

    def test_every_target_in_the_peg_task_names_a_source(self):
        for name, spec in load_task(PEG_TASK)["metrics"].items():
            if "target" in spec or "max" in spec:
                self.assertTrue(spec.get("source", "").strip(), name)

    def test_target_without_a_source_gets_no_pass_line(self):
        task = self.task_file({"time_s": {"target": 10}, "drops": {"max": 0, "source": "a published source"}})
        result = score_file(self.write(COMPLETE), task)
        self.assertIn("unsourced_target:time_s", result["flags"])
        self.assertIs(result["pass"], True)  # 40 s is over 10 s, but that target has no source

    def test_no_sourced_targets_means_no_verdict(self):
        result = score_file(self.write(COMPLETE), self.task_file({"time_s": {"target": 10}, "path_m": {}}))
        self.assertIsNone(result["pass"])
        self.assertIsNone(result["entrustment_level"])

    def test_unknown_metric_in_task_file_is_an_error(self):
        with self.assertRaises(ScoringError):
            score_file(self.write(COMPLETE), self.task_file({"economy_of_motion": {}}))

    def test_quiz_is_not_guessed_without_the_overlay_log(self):
        result = self.score(COMPLETE + [{"t": 5.0, "event": "overlay_answer", "id": "q_001", "choice": 1}])
        self.assertEqual(result["quiz"], {"asked": 1, "correct": None})
        self.assertIn("quiz_unscored_no_overlay_log", result["flags"])

    def test_hints_and_spoken_answers_count_as_assists_in_practice(self):
        log = self.tmp / "o.jsonl"
        log.write_text(json.dumps({"cmd": "overlay_show", "id": "h_1", "kind": "hint", "text": "x"}) + "\n")
        session = self.write(COMPLETE + [{"t": 5.0, "event": "talk_start"}, {"t": 7.0, "event": "talk_end"}])
        self.assertEqual(score_file(session, overlay_log_path=log)["assists"], 2)

    def overlay(self, *lines, session_id="s_t"):
        path = self.tmp / "overlay.jsonl"
        head = [] if session_id is None else [{"schema_version": 1, "session_id": session_id}]
        path.write_text("".join(json.dumps(x) + "\n" for x in head + list(lines)), encoding="utf-8")
        return path

    def test_quiz_card_in_assessed_mode_is_flagged(self):
        log = self.overlay({"t": 5.0, "cmd": "overlay_show", "id": "q_1", "kind": "quiz", "text": "x",
                            "options": ["a", "b"], "answer": 0})
        result = score_file(self.write(COMPLETE, mode="assessed"), overlay_log_path=log)
        self.assertIn("hint_or_quiz_in_assessed_mode", result["flags"])

    def test_practice_without_overlay_log_says_hints_are_uncounted(self):
        self.assertIn("hints_uncounted_no_overlay_log", self.score(COMPLETE)["flags"])

    def test_overlay_log_for_another_session_is_rejected(self):
        with self.assertRaises(ScoringError) as caught:
            score_file(self.write(COMPLETE), overlay_log_path=OVERLAY)  # that log belongs to fake_peg
        self.assertIn("overlay log is for session 'fake_peg'", str(caught.exception))

    def test_overlay_log_that_names_no_session_is_flagged(self):
        log = self.overlay({"t": 5.0, "cmd": "overlay_show", "id": "h_1", "kind": "hint", "text": "x"}, session_id=None)
        result = score_file(self.write(COMPLETE), overlay_log_path=log)
        self.assertIn("overlay_log_names_no_session", result["flags"])
        self.assertEqual(result["assists"], 1)

    def test_cards_shown_outside_the_task_window_are_not_counted(self):
        log = self.overlay({"t": 5.0, "cmd": "overlay_show", "id": "h_1", "kind": "hint", "text": "x"},
                           {"t": 500.0, "cmd": "overlay_show", "id": "h_2", "kind": "hint", "text": "x"})
        self.assertEqual(score_file(self.write(COMPLETE), overlay_log_path=log)["assists"], 1)

    def test_a_question_counts_even_if_the_answer_comes_after_task_end(self):
        late = COMPLETE + [{"t": 39.5, "event": "talk_start"}, {"t": 41.0, "event": "talk_end"}]
        self.assertEqual(self.score(late)["assists"], 1)
        unanswered = COMPLETE + [{"t": 10.0, "event": "talk_start"}]
        self.assertEqual(self.score(unanswered)["assists"], 1)

    def test_feedback_shows_the_same_number_as_metrics(self):
        long_run = COMPLETE[:3] + [{"t": 12345.678, "event": "task_end"}, pose(1.0), pose(2.0, pos=(1234.5674, 0, 0))]
        result = self.score(long_run)
        self.assertEqual(result["metrics"]["time_s"], 12345.68)
        self.assertTrue(any(line.startswith("Time: 12345.68 s") for line in result["feedback"]), result["feedback"])
        self.assertTrue(any(line.startswith("Path length: 1234.567 m") for line in result["feedback"]), result["feedback"])

    def test_entrustment_feedback_says_simulated(self):
        result = score_file(REPO / "sessions" / "fake_peg_assessed.jsonl")
        self.assertIsNone(result["entrustment_level"])  # one attempt is not a rate
        self.assertFalse(any("entrustment" in line for line in result["feedback"]), result["feedback"])
        history = self.tmp / "history"
        history.mkdir()
        for n in range(2):
            head = dict(HEADER, session_id=f"s_h{n}", mode="assessed")
            (history / f"s_h{n}.jsonl").write_text("".join(json.dumps(x) + "\n" for x in [head] + COMPLETE))
        result = score_file(self.write(COMPLETE, mode="assessed", session_id="s_now"), history_dir=history)
        self.assertTrue(any("Simulated entrustment level 4" in line and "no published source" in line
                            and "Not an official assessment" in line for line in result["feedback"]), result["feedback"])


class Entrustment(ScorerCase):
    def test_mapping(self):
        self.assertIsNone(entrustment_level([]))
        self.assertIsNone(entrustment_level([False, False]))  # fewer than three attempts: no level
        self.assertIsNone(entrustment_level([True]))
        self.assertEqual(entrustment_level([False, False, False]), 1)
        self.assertEqual(entrustment_level([True, False, False]), 2)
        self.assertEqual(entrustment_level([True, True, False]), 3)
        self.assertEqual(entrustment_level([True, True, True, True, False]), 4)

    def test_history_never_mixes_practice_and_assessed(self):
        history = self.tmp / "history"
        history.mkdir()
        fail = COMPLETE[:3] + [{"t": 90.0, "event": "task_end"}]
        for n, (mode, lines) in enumerate([("assessed", COMPLETE), ("assessed", COMPLETE), ("practice", fail), ("practice", fail)]):
            head = dict(HEADER, session_id=f"s_{n}", mode=mode)
            (history / f"s_{n}.jsonl").write_text("".join(json.dumps(x) + "\n" for x in [head] + lines))
        current = self.write(COMPLETE, mode="assessed", session_id="s_now")
        self.assertEqual(score_file(current, history_dir=history)["entrustment_level"], 4)  # 3 of 3 assessed passes
        current = self.write(COMPLETE, mode="practice", session_id="s_now")
        self.assertEqual(score_file(current, history_dir=history)["entrustment_level"], 2)  # 1 of 3 practice passes


if __name__ == "__main__":
    unittest.main()
