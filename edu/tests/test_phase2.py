"""Phase 2 tests: rubric rules, the attending, the judge gate and the reports.

    python -m unittest discover -s edu/tests -t .
"""
import json
import tempfile
import unittest
from pathlib import Path

from edu.attending import Attending, BankError, attending_for, load_bank
from edu.attending.runner import Session
from edu.judge import coaching, problems, prompt_for, unsafe_wording
from edu.reports import collect, curriculum_progress, insurer_report, load_curriculum, program_grid, to_markdown
from edu.scorer import ScoringError, load_rubric, load_task, metric_rows, score_file
from edu.tools.make_fake_session import make_session, to_jsonl

REPO = Path(__file__).resolve().parents[2]
QUIZ = REPO / "edu" / "data" / "quiz"
FIXTURE_ASSETS = REPO / "edu" / "fixtures" / "assets"  # case_999 has a cystic duct and artery

CHOLE_STEPS = ["retract_gallbladder", "clear_triangle", "expose_cystic_plate", "critical_view",
               "clip_duct", "clip_artery", "divide_duct", "divide_artery"]


def chole(events, mode="assessed", session_id="s_c"):
    """A chole_cvs session on the placeholder case: all eight steps plus extra events."""
    lines = [{"schema_version": 1, "session_id": session_id, "user_id": "u_t", "task_id": "chole_cvs",
              "case_id": "case_999", "mode": mode}, {"t": 0.0, "event": "task_start"}]
    body = [{"t": 10.0 * (i + 1), "event": f"step_complete:{step}"} for i, step in enumerate(CHOLE_STEPS)]
    body += events + [{"t": 90.0, "event": "task_end"}]
    return lines + sorted(body, key=lambda e: e["t"])


class Tmp(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.tmp = Path(self._tmp.name)
        self.addCleanup(self._tmp.cleanup)

    def write(self, lines, name="s.jsonl"):
        path = self.tmp / name
        path.write_text("".join(json.dumps(line) + "\n" for line in lines), encoding="utf-8")
        return path


class CholeTask(Tmp):
    def test_task_file_has_the_agreed_steps_and_no_unsourced_limits(self):
        task = load_task(REPO / "contracts" / "tasks" / "chole_cvs.json")
        self.assertEqual(task["steps"], CHOLE_STEPS)
        for name, spec in task["metrics"].items():
            self.assertFalse("target" in spec or "max" in spec, name)

    def test_every_rubric_rule_names_a_source(self):
        for path in (REPO / "edu" / "data" / "rubrics").glob("*.json"):
            for rule in load_rubric(path)["rules"]:
                self.assertTrue(rule.get("source", "").strip(), f"{path.name}: {rule['id']}")

    def test_following_the_rules_is_not_a_pass(self):
        """No measure of this task has a published limit, so a clean attempt gets no verdict."""
        good = [{"t": 45.0, "event": "clip_placed:cystic_duct", "tool": "clip_applier"},
                {"t": 75.0, "event": "cut:cystic_duct", "tool": "scissors"}]
        result = score_file(self.write(chole(good)), assets_dir=FIXTURE_ASSETS)
        self.assertIsNone(result["pass"])
        self.assertIsNone(result["entrustment_level"])
        self.assertIn("no_sourced_targets", result["flags"])
        self.assertEqual([f for f in result["flags"] if f.startswith("rule_broken")], [])

    def test_clip_before_critical_view_fails(self):
        early = [{"t": 25.0, "event": "clip_placed:cystic_duct", "tool": "clip_applier"}]
        result = score_file(self.write(chole(early)), assets_dir=FIXTURE_ASSETS)
        self.assertIs(result["pass"], False)
        self.assertIn("rule_broken:cvs_before_clip_or_cut", result["flags"])
        self.assertTrue(any("Rule not followed at 25 s" in line for line in result["feedback"]))

    def test_cut_on_the_wrong_structure_fails(self):
        wrong = [{"t": 75.0, "event": "cut:gallbladder", "tool": "scissors"}]
        result = score_file(self.write(chole(wrong)), assets_dir=FIXTURE_ASSETS)
        self.assertIn("rule_broken:clip_and_cut_only_cystic_structures", result["flags"])
        self.assertNotIn("rule_broken:cvs_before_clip_or_cut", result["flags"])

    def test_rule_without_a_source_is_not_judged(self):
        rubrics = self.tmp / "rubrics"
        rubrics.mkdir()
        (rubrics / "chole_cvs.json").write_text(json.dumps({"schema_version": 1, "task_id": "chole_cvs", "rules": [
            {"id": "r", "kind": "step_before_events", "step": "critical_view", "events": ["cut"], "text": "x"}]}))
        early = [{"t": 5.0, "event": "cut:cystic_duct", "tool": "scissors"}]
        result = score_file(self.write(chole(early)), assets_dir=FIXTURE_ASSETS, rubrics_dir=rubrics)
        self.assertIn("unsourced_rule:r", result["flags"])
        self.assertIsNone(result["pass"])  # nothing sourced to judge against

    def test_malformed_rubric_is_an_error(self):
        rubrics = self.tmp / "rubrics"
        rubrics.mkdir()
        (rubrics / "chole_cvs.json").write_text('{"schema_version": 1, "rules": [{"id": "r", "kind": "nope"}]}')
        with self.assertRaises(ScoringError):
            score_file(self.write(chole([])), assets_dir=FIXTURE_ASSETS, rubrics_dir=rubrics)

    def test_a_rubric_that_would_silently_not_apply_is_an_error(self):
        good = json.loads((REPO / "edu" / "data" / "rubrics" / "chole_cvs.json").read_text())
        session = self.write(chole([]))
        rubrics = self.tmp / "rubrics"
        rubrics.mkdir()

        def broken(change):
            rubric = json.loads(json.dumps(good))
            change(rubric)
            (rubrics / "chole_cvs.json").write_text(json.dumps(rubric))
            with self.assertRaises(ScoringError):
                score_file(session, assets_dir=FIXTURE_ASSETS, rubrics_dir=rubrics)

        broken(lambda r: r["rules"][0].update(events=["clip", "cutt"]))                # event name typo
        broken(lambda r: r["rules"][0].update(events=["clip_placed:cystic_duct"]))
        broken(lambda r: r["rules"][0].update(step="critical_veiw"))                   # not a step of the task
        broken(lambda r: r["rules"][1].update(structures=[{"id": "cystic_duct"}]))
        broken(lambda r: r["rules"][1].update(id=r["rules"][0]["id"]))                 # duplicate rule ID
        broken(lambda r: r.update(task_id="fls_peg_transfer"))                         # another task's rubric
        with self.assertRaises(ScoringError):                                           # folder typo
            score_file(session, assets_dir=FIXTURE_ASSETS, rubrics_dir=self.tmp / "no_such_folder")
        (rubrics / "chole_cvs.json").unlink()
        (rubrics / "chole_cvs.json").mkdir()
        with self.assertRaises(ScoringError):
            score_file(session, assets_dir=FIXTURE_ASSETS, rubrics_dir=rubrics)

    def test_rule_with_no_clip_or_cut_is_reported_as_not_tested(self):
        result = score_file(self.write(chole([])), assets_dir=FIXTURE_ASSETS)
        self.assertTrue(any(line.startswith("Rule not put to the test") for line in result["feedback"]))
        self.assertFalse(any(line.startswith("Rule followed") for line in result["feedback"]))


class QuizBanks(Tmp):
    def test_shipped_banks_follow_the_card_rules(self):
        for path in QUIZ.glob("*.json"):
            bank = load_bank(path)
            self.assertTrue(bank["cards"], path.name)
            for card in bank["cards"]:
                self.assertLess(len(card["text"].split()), 12, card["id"])
                trigger = card["on"].split(":")[0]
                # telemetry events, plus follow-ups to a wrong answer or to a tag on spoken words
                self.assertIn(trigger, ("step_complete", "critical_contact", "drop", "wrong", "tag"), card["id"])
                if trigger == "tag":
                    from edu.attending.tags import TAGS
                    self.assertIn(card["on"].split(":")[1], TAGS, card["id"])

    def test_bank_triggers_use_real_step_names(self):
        for path in QUIZ.glob("*.json"):
            steps = load_task(REPO / "contracts" / "tasks" / path.name)["steps"]
            for card in load_bank(path)["cards"]:
                name, _, arg = card["on"].partition(":")
                if name == "step_complete":
                    self.assertIn(arg, steps, card["id"])

    def test_bad_cards_are_rejected(self):
        base = {"id": "q", "kind": "quiz", "on": "drop", "text": "Short question?", "options": ["a", "b"], "answer": 0, "ttl_s": 15}
        for change in ({"text": "one two three four five six seven eight nine ten eleven twelve"},
                       {"options": ["a", "b", "c", "d", "e"]}, {"answer": 2}, {"ttl_s": 60}, {"kind": "popup"}, {"on": ""}):
            path = self.tmp / "bank.json"
            path.write_text(json.dumps({"schema_version": 1, "cards": [dict(base, **change)]}))
            with self.assertRaises(BankError, msg=str(change)):
                load_bank(path)


class AttendingEngine(Tmp):
    def run_session(self, lines, **kwargs):
        attending = attending_for(lines[0], assets_dir=kwargs.get("assets_dir", FIXTURE_ASSETS))
        sent = []
        for line in lines[1:]:
            sent += [(attending.t, command) for command in attending.feed(line)]
        return attending, sent

    def test_cards_follow_steps_and_carry_anchor_and_highlight(self):
        answers = [{"t": t, "event": "overlay_answer", "id": card, "choice": 0}
                   for t, card in ((22.0, "q_cvs_triangle"), (32.0, "q_cvs_plate"), (42.0, "q_cvs_two_structures"))]
        attending, sent = self.run_session(chole(answers, mode="practice"))
        shows = [c for _, c in sent if c["cmd"] == "overlay_show"]
        self.assertEqual([c["id"] for c in shows], ["q_cvs_triangle", "q_cvs_plate", "q_cvs_two_structures", "d_pause"])
        two = shows[2]
        self.assertEqual((two["anchor"], two["highlight"]), ("cystic_duct", ["cystic_duct", "cystic_artery"]))
        for command in shows:
            self.assertNotIn("answer", command)  # the right answer is never sent to B
            self.assertNotIn("t", command)

    def test_a_card_that_waited_too_long_is_dropped_not_shown_late(self):
        _, sent = self.run_session(chole([], mode="practice"))  # no quiz is answered, so each holds for its ttl
        shows = [(round(t), c["id"]) for t, c in sent if c["cmd"] == "overlay_show"]
        self.assertEqual(shows, [(10, "q_cvs_triangle"), (30, "q_cvs_plate"), (50, "d_pause")])
        self.assertNotIn("q_cvs_two_structures", [card for _, card in shows])  # queued at 30, still waiting at 48

    def test_odd_lines_do_not_crash_or_move_the_clock(self):
        attending = attending_for(chole([], mode="practice")[0], assets_dir=FIXTURE_ASSETS)
        attending.feed({"t": 0.0, "event": "task_start"})
        for t in (int("1" + "0" * 400), float("inf"), float("nan"), -5, True, "3"):
            attending.feed({"t": t, "event": "drop"})
        self.assertEqual(attending.t, 0.0)
        session = Session(self.tmp, assets_dir=FIXTURE_ASSETS, echo=lambda text: None)
        for text in (json.dumps(chole([], mode="practice")[0]), '{"t":1' + "0" * 400 + ',"event":"drop"}',
                     '{"t":Infinity,"event":"drop"}', "[]", "{"):
            session.handle(text)
        self.assertNotIn("Infinity", (self.tmp / "s_c.overlay.jsonl").read_text())

    def test_one_card_at_a_time(self):
        lines = chole([{"t": 11.0, "event": "critical_contact:cystic_duct", "tool": "hook"},
                       {"t": 12.0, "event": "critical_contact:cystic_artery", "tool": "hook"}], mode="practice")
        attending, sent = self.run_session(lines)
        shows = [(t, c["id"]) for t, c in sent if c["cmd"] == "overlay_show" and c["kind"] == "quiz"]
        active_until = 0.0
        for t, card_id in shows:
            self.assertGreaterEqual(t, active_until, card_id)
            active_until = t + 15
        self.assertEqual(len({card_id for _, card_id in shows}), len(shows))  # each card once

    def test_answer_clears_the_card_and_frees_the_next(self):
        lines = chole([{"t": 12.0, "event": "overlay_answer", "id": "q_cvs_triangle", "choice": 0},
                       {"t": 13.0, "event": "critical_contact:cystic_duct", "tool": "hook"}], mode="practice")
        _, sent = self.run_session(lines)
        ids = [(round(t), c["cmd"], c["id"]) for t, c in sent][:3]
        self.assertEqual(ids, [(10, "overlay_show", "q_cvs_triangle"), (12, "overlay_clear", "q_cvs_triangle"),
                               (13, "overlay_show", "q_touch_duct")])

    def test_assessed_mode_shows_no_cards(self):
        _, sent = self.run_session(chole([{"t": 11.0, "event": "critical_contact:cystic_duct", "tool": "hook"}]))
        self.assertEqual(sent, [])

    def test_unknown_structures_are_not_anchored(self):
        _, sent = self.run_session(chole([], mode="practice"), assets_dir=self.tmp)  # no manifest there
        self.assertTrue(all(c["anchor"] is None and c["highlight"] == [] for _, c in sent if c["cmd"] == "overlay_show"))

    def test_silent_when_joined_mid_session(self):
        attending = Attending(load_bank(QUIZ / "chole_cvs.json"))
        self.assertEqual(attending.feed({"t": 10.0, "event": "step_complete:retract_gallbladder"}), [])
        self.assertEqual(attending.ask("how do I switch tools?"), [])

    def test_questions_practice_hint_assessed_controls_only(self):
        practice = attending_for(chole([], mode="practice")[0])
        practice.feed({"t": 0.0, "event": "task_start"})
        typed = practice.ask("when can I clip?")[0]
        self.assertEqual(typed["kind"], "hint")          # counted by the scorer
        self.assertEqual(practice.ask("when can I clip?", spoken=True)[0]["kind"], "caption")
        assessed = attending_for(chole([])[0])
        assessed.feed({"t": 0.0, "event": "task_start"})
        refused = assessed.ask("when can I clip?")[0]
        self.assertEqual(refused["kind"], "caption")
        self.assertIn("only answer questions about the controls and safety", refused["text"])
        self.assertIn("Tab", assessed.ask("how do I switch tools?")[0]["text"])
        unknown = practice.ask("what is the weather?")[0]
        self.assertEqual(unknown["kind"], "caption")     # no help given, so not an assist

    def test_any_mode_but_practice_is_treated_as_assessed(self):
        for mode in ("ASSESSED", "exam", None):
            header = dict(chole([])[0], mode=mode)
            attending = attending_for(header)
            attending.feed({"t": 0.0, "event": "task_start"})
            reply = attending.ask("when can I clip?")[0]
            self.assertEqual(reply["kind"], "caption", mode)
            self.assertIn("only answer questions about the controls and safety", reply["text"], mode)

    def test_a_model_backed_responder_is_gated_and_never_used_when_assessed(self):
        class Model:
            def __init__(self, text): self.text = text
            def answer(self, question, context):
                if self.text is None:
                    raise RuntimeError("model down")
                return {"text": self.text, "topic": "technique"}

        def ask(text, mode="practice"):
            attending = attending_for(chole([], mode=mode)[0], responder=Model(text))
            attending.feed({"t": 0.0, "event": "task_start"})
            return attending.ask("when can I clip?")[0]["text"]

        fixed = ask(None)                                                    # model fails: the fixed answer
        self.assertTrue(fixed)
        self.assertEqual(ask("Clip now, you passed with 95% and are certified."), fixed)
        self.assertEqual(ask("Keep the tip in view and slow down near the duct."), "Keep the tip in view and slow down near the duct.")
        self.assertIn("only answer questions about the controls and safety",
                      ask("Keep the tip in view and slow down near the duct.", mode="assessed"))

    def test_bank_with_a_bad_anchor_or_highlight_is_rejected(self):
        bank = json.loads((QUIZ / "chole_cvs.json").read_text())
        for field, value in (("anchor", ["gallbladder"]), ("highlight", 5), ("highlight", [1])):
            bad = json.loads(json.dumps(bank))
            bad["cards"][0][field] = value
            path = self.tmp / "bank.json"
            path.write_text(json.dumps(bad))
            with self.assertRaises(BankError):
                load_bank(path)

    def test_context_holds_counts_not_scores(self):
        attending, _ = self.run_session(chole([], mode="practice")[:5])
        context = attending.context()
        self.assertEqual(context["steps_done"], CHOLE_STEPS[:3])
        self.assertNotIn("pass", context)
        self.assertNotIn("entrustment_level", context)

    def test_overlay_log_scores_end_to_end(self):
        """The log the attending writes is what the scorer reads."""
        lines = chole([{"t": 12.0, "event": "overlay_answer", "id": "q_cvs_triangle", "choice": 0},
                       {"t": 22.0, "event": "overlay_answer", "id": "q_cvs_plate", "choice": 2}], mode="practice")
        session = Session(self.tmp, assets_dir=FIXTURE_ASSETS, echo=lambda text: None)
        for line in lines:
            session.handle(json.dumps(line))
        session.ask("when can I clip?")  # after task_end: ignored
        result = score_file(self.write(lines, "s_c.jsonl"), assets_dir=FIXTURE_ASSETS,
                            overlay_log_path=self.tmp / "s_c.overlay.jsonl")
        self.assertEqual(result["quiz"], {"asked": 3, "correct": 1})
        self.assertEqual(result["assists"], 0)
        self.assertEqual(result["flags"], ["no_sourced_targets"])


class JudgeGate(Tmp):
    def setUp(self):
        super().setUp()
        self.score = score_file(REPO / "sessions" / "fake_peg.jsonl",
                                overlay_log_path=REPO / "edu" / "fixtures" / "fake_peg.overlay.jsonl")
        self.rows = metric_rows(load_task(REPO / "contracts" / "tasks" / "fls_peg_transfer.json"), self.score["metrics"])
        self.rubric = load_rubric(REPO / "edu" / "data" / "rubrics" / "fls_peg_transfer.json")

    def test_plain_coaching_in_words_is_allowed(self):
        for text in ("Bring the second grasper to the middle sooner, and move in straight lines between pegs.",
                     "Close the jaws fully before you lift. Slow down at the hand-off."):
            self.assertEqual(problems(text, self.score, self.rows), [], text)

    def test_numbers_verdicts_and_official_wording_are_rejected(self):
        rejected = (
            # any number, even one that is in the score, since it can be given a new meaning
            "You took 52.1 s.", "59.05 minutes", "48% slower", "300 drops", "59.05e3", "level4", "top5", "x2",
            "five drops", "Level IV", "You were \u00bd a second off.", "twice as fast", "You were eight percent over.",
            # the verdict belongs to the scorer and the page
            "You pass.", "That is a pass.", "A passing performance.", "Successful attempt.", "You made it.",
            "You met every target.", "You passed! The object was not passed cleanly at first.", "Nice, you passed.",
            "You did not pass.", "A failing attempt.", "This was a failure.", "You didn't pass.", "Unsuccessful attempt.",
            # nothing that reads as an official assessment
            "You are now certified for peg transfer.", "You are now licenced.", "You are competent.",
            "You are qualified.", "Cleared for surgery.", "You are cleared to operate.", "Meets ABS requirements.",
            "Signed off for independent practice.", "You may now operate on real patients.",
            "This counts as an official assessment.",
            # counts and verdicts in other words
            "You dropped one peg.", "A single drop occurred.", "Dozens of errors.", "No errors at all.",
            "You achieved the target.", "You are within the limit.", "You cleared the bar.", "Top score!",
            "Good enough for the exam.", "You are a surgeon now.", "You would do well on a real case.",
            # look-alike characters and odd spacing must not slip past the word lists
            "You\u2019re cleared\u00a0for surgery.", "You are ready\nto operate.", "You p\u0430ssed.",
            "You \uff50\uff41\uff53\uff53\uff45\uff44.",
            "", "   ", None, 5, "x" * 701,
        )
        for text in rejected:
            self.assertTrue(problems(text, self.score, self.rows), text)

    def test_fallback_is_used_when_the_model_text_fails_the_gate(self):
        bad = coaching(self.score, self.rows, self.rubric, provider=lambda prompt: "You passed in 30 seconds!")
        self.assertEqual(bad["source"], "fixed")
        self.assertTrue(bad["rejected"])
        self.assertEqual(bad["lines"], coaching(self.score, self.rows, self.rubric)["lines"])
        down = coaching(self.score, self.rows, self.rubric, provider=lambda prompt: 1 / 0)
        self.assertEqual((down["source"], down["rejected"]), ("fixed", ["provider failed: ZeroDivisionError"]))
        good = coaching(self.score, self.rows, self.rubric, provider=lambda prompt: "You are close. Hand over sooner.")
        self.assertEqual(good["source"], "model")

    def test_shipped_coaching_and_answers_hold_no_official_wording(self):
        for folder in ("rubrics", "quiz"):
            for path in sorted((REPO / "edu" / "data" / folder).glob("*.json")):
                data = json.loads(path.read_text())
                texts = list(data.get("coaching", {}).values()) + [e["answer"] for e in data.get("faq", [])]
                for text in texts:
                    found = [f for f in unsafe_wording(text) if "official" in f]  # "pass" here means hand over
                    self.assertEqual(found, [], (path.name, text))

    def test_fixed_coaching_targets_what_was_missed(self):
        lines = coaching(self.score, self.rows, self.rubric)["lines"]
        self.assertEqual(lines, [self.rubric["coaching"]["time_s"]])  # time missed, drops fine

    def test_prompt_carries_the_result_and_the_rules(self):
        prompt = prompt_for(self.score, self.rows, self.rubric)
        self.assertIn("52.1", prompt)
        self.assertIn("Write no numbers at all", prompt)
        self.assertIn("Do not mention the result", prompt)


class Reports(Tmp):
    def cohort(self):
        folder = self.tmp / "cohort"
        folder.mkdir()
        plan = {"r_a": [("practice", 60.0), ("assessed", 46.0), ("assessed", 45.0)],
                "r_b": [("assessed", 55.0), ("assessed", 47.0), ("practice", 44.0)]}
        for learner, attempts in plan.items():
            for n, (mode, seconds) in enumerate(attempts, 1):
                sid = f"{learner}_{n:02d}"
                (folder / f"{sid}.jsonl").write_text(to_jsonl(make_session(sid, mode, seconds, user_id=learner)))
        (folder / "zz_bad.jsonl").write_text("not json\n")
        return collect([folder])

    def test_grid_keeps_practice_and_assessed_apart(self):
        found = self.cohort()
        grid = program_grid(found["attempts"])
        cell = grid["cells"]["r_a"]["fls_peg_transfer"]
        self.assertEqual((cell["assessed"]["attempts"], cell["assessed"]["passes"]), (2, 2))
        self.assertEqual((cell["practice"]["attempts"], cell["practice"]["passes"]), (1, 0))
        self.assertEqual(grid["cells"]["r_b"]["fls_peg_transfer"]["assessed"]["passes"], 1)
        self.assertIn("Simulated", grid["level_label"])
        self.assertEqual([item["file"] for item in found["unscored"]], ["zz_bad.jsonl"])

    def test_a_recording_counts_once_however_many_copies_exist(self):
        found = self.cohort()
        folder = self.tmp / "cohort"
        (folder / "copy_of_r_a_02.jsonl").write_text((folder / "r_a_02.jsonl").read_text())
        twice = collect([folder, folder])
        self.assertEqual([a["session_id"] for a in twice["attempts"]], [a["session_id"] for a in found["attempts"]])
        self.assertEqual(program_grid(twice["attempts"]), program_grid(found["attempts"]))
        self.assertTrue(any("counted once" in item["reason"] for item in twice["unscored"]))

    def test_times_come_from_completed_attempts_only(self):
        folder = self.tmp / "cohort"
        self.cohort()
        aborted = [json.loads(line) for line in to_jsonl(make_session("r_a_09", "assessed", 46.0, user_id="r_a")).splitlines()]
        aborted = [line for line in aborted if line.get("t", 0) <= 3.0 and line.get("event") != "task_end"]
        (folder / "r_a_09.jsonl").write_text("".join(json.dumps(line) + "\n" for line in aborted))
        cell = program_grid(collect([folder])["attempts"])["cells"]["r_a"]["fls_peg_transfer"]["assessed"]
        self.assertEqual((cell["attempts"], cell["completed"], cell["passes"]), (3, 2, 2))
        self.assertEqual((cell["best_time_s"], cell["median_time_s"]), (45.0, 45.5))

    def test_help_recorded_in_an_assessed_attempt_is_shown_to_the_insurer(self):
        folder = self.tmp / "cohort"
        self.cohort()
        (folder / "r_a_02.overlay.jsonl").write_text(
            json.dumps({"schema_version": 1, "session_id": "r_a_02"}) + "\n"
            + json.dumps({"cmd": "overlay_show", "id": "h1", "kind": "hint", "text": "x", "ttl_s": 5, "t": 5.0}) + "\n")
        found = collect([folder])
        row = next(r for r in insurer_report(found["attempts"], found["unscored"])["rows"] if r["learner"] == "r_a")
        self.assertEqual(row["attempts_with_help_flag"], 1)
        self.assertIn("Attempts flagged for help", to_markdown(insurer_report(found["attempts"], found["unscored"])))

    def test_an_odd_header_is_listed_and_never_fatal(self):
        folder = self.tmp / "cohort"
        self.cohort()
        for name, user in (("odd_a", ["x"]), ("odd_b", ""), ("odd_c", None)):
            lines = [json.loads(line) for line in to_jsonl(make_session(name, "assessed", 46.0)).splitlines()]
            lines[0]["user_id"] = user
            (folder / f"{name}.jsonl").write_text("".join(json.dumps(line) + "\n" for line in lines))
        found = collect([folder])
        report = insurer_report(found["attempts"], found["unscored"])
        self.assertEqual(report["assessed_attempts"], sum(row["attempts"] for row in report["rows"]))
        self.assertEqual(len([i for i in found["unscored"] if i["file"].startswith("odd_")]), 3)
        self.assertEqual(len(program_grid(found["attempts"], found["unscored"])["attempts_not_scored"]), 4)

    def test_curriculum_file_must_name_itself(self):
        folder = self.tmp / "curricula"
        folder.mkdir()
        (folder / "mine.json").write_text(json.dumps({"schema_version": 1, "requirements": []}))
        with self.assertRaises(ScoringError):
            load_curriculum("mine", folder)

    def test_insurer_report_is_assessed_only_and_names_sources(self):
        found = self.cohort()
        report = insurer_report(found["attempts"], found["unscored"])
        self.assertEqual(report["assessed_attempts"], 4)
        self.assertTrue(all(limit["source"] for limit in report["tasks"]["fls_peg_transfer"]["limits"]))
        text = to_markdown(report)
        self.assertIn("Record of simulated training. Not an official assessment.", text)
        self.assertIn("zz_bad.jsonl", text)
        for word in ("certif", "licens", "cleared", "competent"):
            self.assertNotIn(word, text.lower())

    def test_curriculum_progress_and_site_override(self):
        found = self.cohort()
        base = load_curriculum("laparoscopic_cholecystectomy")
        rows = {row["task_id"]: row for row in curriculum_progress(base, found["attempts"])["learners"]["r_a"]}
        self.assertIs(rows["fls_peg_transfer"]["met"], True)        # two assessed passes in a row
        self.assertIsNone(rows["chole_cvs"]["met"])                 # no sourced requirement: no "met" line
        rows_b = {row["task_id"]: row for row in curriculum_progress(base, found["attempts"])["learners"]["r_b"]}
        self.assertIs(rows_b["fls_peg_transfer"]["met"], False)     # only one pass, and practice does not count
        site = load_curriculum("example_site_cholecystectomy")
        self.assertEqual(site["base"], "laparoscopic_cholecystectomy")
        self.assertEqual([r["consecutive_passes"] for r in site["requirements"]], [2, 2])
        with self.assertRaises(ScoringError):
            load_curriculum("../rubrics/chole_cvs")


if __name__ == "__main__":
    unittest.main()
