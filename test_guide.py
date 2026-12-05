"""Step guide, card switches, decision cards and spoken answers (edu/attending)."""
import json
import unittest
from pathlib import Path

from edu.attending import attending_for
from edu.attending.engine import match_option
from edu.attending.guide import GuideError, LEVELS, SETTING_KEYS, load_guide, settings_for
from edu.attending.tags import TAGS, only_known, rule_tags
from edu.scorer import load_task

REPO = Path(__file__).resolve().parents[2]
FIXTURE_ASSETS = REPO / "edu" / "fixtures" / "assets"
STEPS = load_task(REPO / "contracts" / "tasks" / "chole_cvs.json")["steps"]


def session(mode="practice", **kwargs):
    header = {"schema_version": 1, "session_id": "s_g", "user_id": "u", "task_id": "chole_cvs",
              "case_id": "case_000", "mode": mode}
    return attending_for(header, assets_dir=FIXTURE_ASSETS, **kwargs)


def run(attending, lines):
    """Feed (t, event) pairs; return every overlay_show id in order."""
    shown = []
    for t, event in lines:
        line = {"t": t, "event": event} if isinstance(event, str) else dict(event, t=t)
        shown += [c["id"] for c in attending.feed(line) if c["cmd"] == "overlay_show"]
    return shown


class Guide(unittest.TestCase):
    def test_guide_matches_the_task_file_and_names_a_source_for_everything(self):
        guide = load_guide(REPO / "edu" / "data" / "guides" / "chole_cvs.json", STEPS)
        self.assertEqual([item["step"] for item in guide["steps"]], STEPS)
        for item in guide["steps"] + guide["watch"] + guide["decisions"]:
            self.assertTrue(all(key in guide["sources"] for key in item["source"]))
        self.assertIn("Assumption", guide["stall"]["basis"])  # no published threshold: said so in the file
        with self.assertRaises(GuideError):
            load_guide(REPO / "edu" / "data" / "guides" / "chole_cvs.json", STEPS[::-1])

    def test_every_structure_that_must_not_be_clipped_has_contact_clip_and_cut_warnings(self):
        guide = load_guide(REPO / "edu" / "data" / "guides" / "chole_cvs.json", STEPS)
        watched = {item["on"] for item in guide["watch"]}
        for structure in ("common_bile_duct", "common_hepatic_duct", "right_hepatic_artery"):
            for event in ("critical_contact", "clip_placed", "cut"):
                self.assertIn(f"{event}:{structure}", watched)
        header = {"schema_version": 1, "session_id": "s_w", "user_id": "u", "task_id": "chole_cvs",
                  "case_id": "case_001", "mode": "practice"}
        shown = run(attending_for(header), [(0.0, "task_start"),
                                            (5.0, {"event": "critical_contact:common_hepatic_duct", "tool": "hook"}),
                                            (40.0, {"event": "critical_contact:right_hepatic_artery", "tool": "hook"})])
        self.assertIn("w_chd_contact", shown)
        self.assertIn("w_rha_contact", shown)
        assessed = run(attending_for(dict(header, mode="assessed")),
                       [(0.0, "task_start"), (5.0, {"event": "critical_contact:common_hepatic_duct", "tool": "hook"})])
        self.assertNotIn("w_chd_contact", assessed)  # hints are locked off when assessed

    def test_every_switch_exists_at_every_level_and_help_is_locked_off_when_assessed(self):
        for level in LEVELS.values():
            self.assertEqual(set(level), set(SETTING_KEYS))
        assessed = settings_for("assessed")
        self.assertFalse(any(assessed[k] for k in ("announce", "quiz", "hints", "labels", "pause_card", "bailout_card")))
        for key in ("hints", "quiz", "pause_card"):
            with self.assertRaises(GuideError):
                settings_for("assessed", overrides={key: True})
        self.assertFalse(settings_for("assessed", overrides={"transcript": False})["transcript"])
        with self.assertRaises(GuideError):
            settings_for("practice", overrides={"nope": True})
        with self.assertRaises(GuideError):
            settings_for("practice", overrides={"quiz": "yes"})

    def test_guided_practice_announces_each_step_and_counts_it_as_help(self):
        attending = session(level="guided", overrides={"quiz": False})
        shown = run(attending, [(0, "task_start"), (10, "step_complete:retract_gallbladder"),
                                (20, "step_complete:clear_triangle")])
        self.assertEqual(shown, ["g_retract_gallbladder", "g_clear_triangle", "g_expose_cystic_plate"])
        self.assertTrue(all(entry["kind"] == "hint" for entry in attending.log[1:]))  # the scorer counts hints
        self.assertEqual(attending.log[0]["settings"]["level"], "guided")

    def test_plain_practice_stays_quiet_and_assessed_shows_nothing(self):
        self.assertEqual(run(session(overrides={"quiz": False}), [(0, "task_start")]), [])
        events = [(0, "task_start")] + [(5 * i + 5, f"step_complete:{step}") for i, step in enumerate(STEPS)]
        self.assertEqual(run(session("assessed"), events), [])

    def test_each_kind_of_card_can_be_switched_off(self):
        events = [(0, "task_start"), (5, "step_complete:retract_gallbladder"),
                  (40, "step_complete:clear_triangle"), (60, "step_complete:expose_cystic_plate"),
                  (80, "step_complete:critical_view")]
        self.assertIn("d_pause", run(session(), events))
        quiet = run(session(overrides={"pause_card": False, "quiz": False}), events)
        self.assertEqual(quiet, ["c_cvs_pause"])  # the plain caption returns when the decision card is off
        self.assertEqual(run(session(overrides={"pause_card": False, "quiz": False, "captions": False}), events), [])

    def test_pause_card_is_logged_as_a_decision_and_a_wrong_pick_brings_a_follow_up(self):
        attending = session(overrides={"quiz": False})
        run(attending, [(0, "task_start"), (5, "step_complete:critical_view")])
        entry = attending.log[-1]
        self.assertEqual((entry["id"], entry["role"], entry["accept"]), ("d_pause", "pause", [0]))
        sent = attending.feed({"t": 7, "event": "overlay_answer", "id": "d_pause", "choice": 1})
        self.assertEqual([c.get("id") for c in sent], ["d_pause", "h_follow_not_yet"])
        self.assertNotIn("role", sent[1])  # private fields never go to B

    def test_bail_out_card_appears_once_when_the_dissection_stalls(self):
        attending = session(overrides={"quiz": False})
        run(attending, [(0, "task_start"), (5, "step_complete:retract_gallbladder")])
        pose = {"tool": "hook", "pos": [0, 0, 0], "rot": [0, 0, 0, 1], "jaw": 0, "contact": None, "force": None}
        self.assertEqual(run(attending, [(200, pose)]), [])
        self.assertEqual(run(attending, [(246, pose), (247, pose)]), ["d_bailout"])
        self.assertEqual(attending.log[-1]["accept"], [1, 2, 3])
        self.assertEqual(run(session(overrides={"quiz": False, "bailout_card": False}),
                             [(0, "task_start"), (5, "step_complete:retract_gallbladder"), (300, pose)]), [])

    def test_a_spoken_answer_picks_the_option_and_is_logged_with_its_tags(self):
        attending = session()
        run(attending, [(0, "task_start"), (5, "step_complete:expose_cystic_plate")])
        sent = attending.ask("I think three structures enter", spoken=True)
        self.assertEqual([c.get("id") for c in sent], ["q_cvs_two_structures", "h_follow_two_structures"])
        said = [entry["said"] for entry in attending.log if "said" in entry][0]
        self.assertEqual((said["card"], said["choice"]), ("q_cvs_two_structures", 2))
        self.assertIn("text", said)

    def test_transcript_off_keeps_the_pick_but_not_the_words(self):
        attending = session(overrides={"transcript": False})
        run(attending, [(0, "task_start"), (5, "step_complete:expose_cystic_plate")])
        attending.ask("two, the cystic duct and the artery", spoken=True)
        said = [entry["said"] for entry in attending.log if "said" in entry]
        self.assertEqual(said, [{"card": "q_cvs_two_structures", "choice": 0}])
        attending.ask("where is the cystic duct", spoken=True)  # a question: nothing about it is kept
        self.assertEqual(len([entry for entry in attending.log if "said" in entry]), 1)

    def test_what_the_learner_says_can_change_the_next_question(self):
        attending = session(overrides={"quiz": True})
        run(attending, [(0, "task_start")])
        sent = attending.ask("I cannot see the anatomy, it is bleeding", spoken=True, tags=["asks_for_help", "made_up"])
        self.assertIn("q_follow_unclear", [c.get("id") for c in sent])
        said = [entry["said"] for entry in attending.log if "said" in entry][0]
        self.assertEqual(said["tags"], ["asks_for_help", "reports_problem"])  # closed list only

    def test_tags_and_option_matching_are_fixed_rules(self):
        self.assertEqual(rule_tags("Pausing. Only two structures: cystic duct and cystic artery."),
                         ["names_structure", "confirms_criteria", "announces_pause"])
        self.assertEqual(rule_tags("nice weather"), [])
        self.assertEqual(only_known(["x", "asks_for_help", "asks_for_help"]), ["asks_for_help"])
        self.assertEqual(set(TAGS), set(only_known(list(TAGS))))
        options = ["Keep dissecting", "Image the ducts", "Call for help", "Bail out: subtotal or open"]
        self.assertEqual(match_option("I would call for help", options), 2)
        self.assertEqual(match_option("the second one", options), 1)
        self.assertIsNone(match_option("hmm", options))
        self.assertIsNone(match_option("dissecting ducts", options))  # a tie is not an answer

    def test_decision_cards_do_not_count_as_quiz_questions_in_the_score(self):
        import tempfile
        from edu.scorer import score_file
        attending = session(overrides={"quiz": False})
        lines = [attending.header, {"t": 0, "event": "task_start"}]
        lines += [{"t": 5.0 * (i + 1), "event": f"step_complete:{step}"} for i, step in enumerate(STEPS)]
        lines.insert(6, {"t": 21.0, "event": "overlay_answer", "id": "d_pause", "choice": 0})
        lines.append({"t": 60.0, "event": "task_end"})
        for line in lines[1:]:
            attending.feed(line)
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "s_g.jsonl"
            path.write_text("".join(json.dumps(line) + "\n" for line in lines), encoding="utf-8")
            log = Path(tmp) / "s_g.overlay.jsonl"
            log.write_text(attending.log_text(), encoding="utf-8")
            result = score_file(path, assets_dir=FIXTURE_ASSETS, overlay_log_path=log)
        self.assertEqual(result["quiz"], {"asked": 0, "correct": 0})
        self.assertFalse([flag for flag in result["flags"] if flag.startswith("overlay_answer_unknown_id")])


if __name__ == "__main__":
    unittest.main()
