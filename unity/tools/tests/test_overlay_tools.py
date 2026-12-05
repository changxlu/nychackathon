"""Tests for overlay_contract.py, overlay_cli.py and fake_c.py (Contract 4 tools). Run from the repo root:

    python3 -m unittest discover -s unity/tools/tests -v

Standard library + websockets only. Servers run on 127.0.0.1 with a port picked by the OS (never 8765):
replay_server.py in a subprocess (ServerProcess from test_tools) or conformance.kit.replay_in_process.
"""
import asyncio
import copy
import json
import subprocess
import sys
import tempfile
import time
import unittest
from pathlib import Path
from unittest import mock

TOOLS = Path(__file__).resolve().parents[1]
REPO_ROOT = TOOLS.parents[1]
TESTS = Path(__file__).resolve().parent
sys.path.insert(0, str(TOOLS))
sys.path.insert(0, str(TESTS))

import overlay_contract as oc  # noqa: E402
import validate_session as vs  # noqa: E402
from test_tools import ServerProcess  # noqa: E402

SAMPLE = TOOLS / "samples" / "s_sample_peg.jsonl"
CLI = TOOLS / "overlay_cli.py"
IDS_JSON = REPO_ROOT / "contracts" / "ids.json"
SCENARIO_FILES = ("contract4_examples", "kinds", "anchors_highlight", "ttl_pause", "quiz_answer")

# AGENTS.md Contract 4, C to B, as written there.
QUIZ = {"cmd": "overlay_show", "id": "q_014", "kind": "quiz", "text": "Which structure is this?",
        "options": ["cystic duct", "common bile duct", "cystic artery"],
        "anchor": "cystic_duct", "highlight": ["cystic_duct"], "ttl_s": 20}
CAPTION = {"cmd": "overlay_show", "id": "c_015", "kind": "caption",
           "text": "Retract the fundus up and to the right.", "ttl_s": 6}
CLEAR = {"cmd": "overlay_clear", "id": "q_014"}
HINT = {"cmd": "overlay_show", "id": "h_001", "kind": "hint", "text": "Sample hint text.",
        "anchor": None, "ttl_s": 10}


def with_(base, **over):
    o = copy.deepcopy(base)
    o.update(over)
    return o


def without(base, *keys):
    o = copy.deepcopy(base)
    for k in keys:
        o.pop(k, None)
    return o


def run_cli(*args, timeout=30):
    return subprocess.run([sys.executable, str(CLI), *args], stdin=subprocess.DEVNULL,
                          capture_output=True, text=True, timeout=timeout)


def wait_until(pred, timeout=5.0):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if pred():
            return True
        time.sleep(0.05)
    return pred()


# ---- overlay_contract: commands ---------------------------------------------------------------------

class ValidateCommandTests(unittest.TestCase):
    def test_contract4_examples_accepted(self):
        for obj in (QUIZ, CAPTION, CLEAR):
            errors, warnings = oc.validate_command(obj)
            self.assertEqual(errors, [], obj)
            self.assertEqual(warnings, [], obj)
            oc.check_command(obj)  # does not raise

    def test_every_scenario_send_step_accepted(self):
        sent = 0
        for name in SCENARIO_FILES:
            path = oc.SCENARIOS_DIR / f"{name}.json"
            sc = oc.load_scenario(path)
            self.assertEqual(oc.validate_scenario(sc), [], name)
            for i, st in enumerate(sc["steps"], 1):
                if "send" in st:
                    sent += 1
                    errors, _ = oc.validate_command(st["send"])
                    self.assertEqual(errors, [], f"{name} step {i}")
        self.assertGreaterEqual(sent, 15)

    def test_contract4_examples_scenario_is_byte_equal(self):
        sends = [st["send"] for st in oc.load_scenario(oc.SCENARIOS_DIR / "contract4_examples.json")["steps"]
                 if "send" in st]
        self.assertEqual(sends, [QUIZ, CAPTION, CLEAR])

    def test_invalid_commands_refused_naming_the_field(self):
        cases = [
            ("unknown cmd", with_(QUIZ, cmd="overlay_flash"), "cmd"),
            ("missing id", without(QUIZ, "id"), "id"),
            ("empty id", with_(QUIZ, id=""), "id"),
            ("unknown kind", with_(QUIZ, kind="popup"), "kind"),
            ("text missing", without(CAPTION, "text"), "text"),
            ("extra key", with_(CAPTION, color="red"), "color"),
            ("options on a hint", with_(HINT, options=["a", "b"]), "options"),
            ("quiz without options", without(QUIZ, "options"), "options"),
            ("options not strings", with_(QUIZ, options=[1, 2]), "options"),
            ("unknown anchor id", with_(QUIZ, anchor="spleen_xyz"), "anchor"),
            ("highlight unknown id", with_(QUIZ, highlight=["cystic_duct", "spleen_xyz"]), "highlight"),
            ("highlight not a list", with_(QUIZ, highlight="cystic_duct"), "highlight"),
            ("ttl_s negative", with_(CAPTION, ttl_s=-1), "ttl_s"),
            ("ttl_s true", with_(CAPTION, ttl_s=True), "ttl_s"),
            ("pause 'yes'", with_(QUIZ, pause="yes"), "pause"),
            ("overlay_clear without id", {"cmd": "overlay_clear"}, "id"),
            ("overlay_clear extra key", with_(CLEAR, kind="quiz"), "kind"),
            ("not an object", ["overlay_show"], "object"),
        ]
        for label, obj, field in cases:
            with self.subTest(label):
                errors, _ = oc.validate_command(obj)
                self.assertTrue(errors, f"{label} was accepted: {obj}")
                self.assertTrue(any(field in e for e in errors), f"{label}: {errors}")
                with self.assertRaises(oc.CommandError) as cm:
                    oc.check_command(obj)
                self.assertIsInstance(cm.exception, ValueError)
                self.assertIn(field, str(cm.exception))

    def test_structure_ids_argument_is_used(self):
        errors, _ = oc.validate_command(with_(QUIZ, anchor="custom_part", highlight=["custom_part"]),
                                        structure_ids={"custom_part"})
        self.assertEqual(errors, [])
        errors, _ = oc.validate_command(QUIZ, structure_ids={"custom_part"})
        self.assertTrue(any("cystic_duct" in e for e in errors), errors)

    def test_warnings(self):
        cases = [
            ("10 options", with_(QUIZ, options=[f"o{i}" for i in range(10)]), "9"),
            ("text 1201 chars", with_(CAPTION, text="x" * 1201), "1200"),
            ("anchor on a caption", with_(CAPTION, anchor="cystic_duct"), "caption"),
            ("ttl_s 0", with_(CAPTION, ttl_s=0), "ttl_s"),
            ("ttl_s missing", without(CAPTION, "ttl_s"), "ttl_s"),
        ]
        for label, obj, needle in cases:
            with self.subTest(label):
                errors, warnings = oc.validate_command(obj)
                self.assertEqual(errors, [], label)
                self.assertTrue(any(needle in w for w in warnings), f"{label}: {warnings}")
        _, warnings = oc.validate_command(with_(CAPTION, text="x" * 1200))
        self.assertEqual(warnings, [])

    def test_builders_and_dumps(self):
        q = oc.show("q_014", "quiz", "Which structure is this?",
                    options=["cystic duct", "common bile duct", "cystic artery"],
                    anchor="cystic_duct", highlight=["cystic_duct"], ttl_s=20)
        self.assertEqual(q, QUIZ)
        self.assertEqual(oc.show("c_015", "caption", "Retract the fundus up and to the right.", ttl_s=6), CAPTION)
        self.assertNotIn("anchor", oc.show("h_1", "hint", "t"))
        self.assertIn("anchor", oc.show("h_1", "hint", "t", anchor=None))
        self.assertIsNone(oc.show("h_1", "hint", "t", anchor=None)["anchor"])
        self.assertEqual(oc.clear("q_014"), CLEAR)
        self.assertEqual(oc.dumps(CLEAR), '{"cmd":"overlay_clear","id":"q_014"}')

    def test_classify_line(self):
        self.assertEqual(oc.classify_line('{"schema_version":1,"session_id":"s"}'), "header")
        self.assertEqual(oc.classify_line('{"t":1.0,"event":"talk_start"}'), "event")
        self.assertEqual(oc.classify_line('{"t":1.0,"tool":"grasper_L","pos":[0,0,0]}'), "pose")
        self.assertEqual(oc.classify_line("not json"), "other")
        self.assertEqual(oc.classify_line("[1,2]"), "other")


# ---- overlay_contract: replies, ids, scenarios ------------------------------------------------------

class ReplyAndIdsTests(unittest.TestCase):
    def test_check_reply_good(self):
        for obj in ({"t": 31.2, "event": "overlay_answer", "id": "q_014", "choice": 0},
                    {"t": 40.0, "event": "talk_start"},
                    {"t": 43.1, "event": "talk_end"},
                    {"t": 1.0, "event": "drop", "tool": "grasper_L"}):  # not a reply event: not checked
            self.assertEqual(oc.check_reply(obj), [], obj)

    def test_check_reply_bad(self):
        good = {"t": 31.2, "event": "overlay_answer", "id": "q_014", "choice": 0}
        cases = [
            ("choice -1", with_(good, choice=-1), "choice"),
            ("choice true", with_(good, choice=True), "choice"),
            ("choice 1.0", with_(good, choice=1.0), "choice"),
            ("extra key", with_(good, kind="quiz"), "kind"),
            ("missing t", without(good, "t"), "t"),
            ("missing id", without(good, "id"), "id"),
            ("empty id", with_(good, id=""), "id"),
            ("t negative", with_(good, t=-0.5), "t"),
            ("talk_start extra key", {"t": 1.0, "event": "talk_start", "id": "x"}, "id"),
            ("talk_end missing t", {"event": "talk_end"}, "t"),
            ("talk_end t string", {"t": "1.0", "event": "talk_end"}, "t"),
        ]
        for label, obj, field in cases:
            with self.subTest(label):
                errors = oc.check_reply(obj)
                self.assertTrue(errors, f"{label} passed: {obj}")
                self.assertTrue(any(field in e for e in errors), f"{label}: {errors}")

    def test_default_structure_ids_reads_contracts_ids_json(self):
        ids = oc.default_structure_ids()
        self.assertTrue(vs.STRUCTURE_IDS <= ids)
        if IDS_JSON.is_file():
            listed = set(json.loads(IDS_JSON.read_text(encoding="utf-8"))["structures"])
            self.assertTrue(listed <= ids, listed - ids)
        with tempfile.TemporaryDirectory() as d:
            extra = Path(d) / "ids.json"
            extra.write_text(json.dumps({"schema_version": 1, "structures": ["test_only_id"]}), encoding="utf-8")
            with mock.patch.object(oc, "IDS_JSON", extra):
                self.assertIn("test_only_id", oc.default_structure_ids())
            with mock.patch.object(oc, "IDS_JSON", Path(d) / "missing.json"):
                self.assertEqual(oc.default_structure_ids(), set(vs.STRUCTURE_IDS))

    def test_load_structure_ids_manifest_and_extra(self):
        manifest = {"schema_version": 1, "case_id": "case_001", "source": "TCIA <collection>", "modality": "CT",
                    "structures": [{"id": "gallbladder", "mesh": "gallbladder.glb", "critical": False,
                                    "tissue": "soft", "origin": "auto"}]}
        with tempfile.TemporaryDirectory() as d:
            m = Path(d) / "manifest.json"
            m.write_text(json.dumps(manifest), encoding="utf-8")
            x = Path(d) / "extra.json"
            x.write_text(json.dumps(["test_only_id"]), encoding="utf-8")
            self.assertEqual(oc.load_structure_ids(manifest=m), {"gallbladder"})
            self.assertEqual(oc.load_structure_ids(manifest=m, ids=x), {"gallbladder", "test_only_id"})
            self.assertIn("test_only_id", oc.load_structure_ids(ids=x))

    def test_scenario_format_errors(self):
        bad = [
            {"name": "x", "description": "d", "steps": [], "extra": 1},
            {"name": "x", "description": "d", "steps": [{"send": CLEAR, "wait_s": 1}]},
            {"name": "x", "description": "d", "steps": [{"wait_s": -1}]},
            {"name": "x", "description": "d", "steps": [{"wait_s": 1, "timeout_s": 2}]},
            {"name": "x", "description": "d", "steps": [{"expect": {"event": "talk_end"}, "timeout_s": 0}]},
            {"name": "x", "description": "d", "steps": [{"send_raw": {"cmd": "x"}}]},
            {"description": "d", "steps": []},
        ]
        for obj in bad:
            with self.subTest(obj=obj):
                self.assertTrue(oc.validate_scenario(obj))
        # send steps are checked against Contract 4; send_raw never is
        self.assertTrue(oc.validate_scenario({"name": "x", "description": "d",
                                              "steps": [{"send": without(QUIZ, "options")}]}))
        self.assertEqual(oc.validate_scenario({"name": "x", "description": "d",
                                               "steps": [{"send_raw": "{not json"}]}), [])
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "bad.json"
            p.write_text("{not json", encoding="utf-8")
            with self.assertRaises(ValueError):
                oc.load_scenario(p)
            with self.assertRaises(ValueError):
                oc.load_scenario(Path(d) / "missing.json")


# ---- overlay_cli in a subprocess --------------------------------------------------------------------

class OverlayCliTests(unittest.TestCase):
    def test_example_quiz_dry_run(self):
        r = run_cli("example", "quiz", "--dry-run")
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        self.assertIn("-> " + oc.dumps(QUIZ), r.stdout)

    def test_invalid_show_refused(self):
        r = run_cli("show", "--kind", "quiz", "--text", "Sample question.", "--dry-run")
        self.assertEqual(r.returncode, 1, r.stdout + r.stderr)
        self.assertIn("REFUSED:", r.stdout)
        self.assertIn("options", r.stdout)
        self.assertNotIn("-> ", r.stdout)

    def test_cannot_connect_exits_2(self):
        r = run_cli("example", "caption", "--url", "ws://127.0.0.1:1", "--listen", "0")
        self.assertEqual(r.returncode, 2, r.stdout + r.stderr)
        self.assertIn("cannot connect", r.stdout + r.stderr)

    def test_raw_sends_invalid_command_to_replay(self):
        server = ServerProcess(SAMPLE, "--speed", "10", "--loop")
        try:
            r = run_cli("show", "--kind", "quiz", "--text", "Sample question.", "--id", "q_raw",
                        "--raw", "--url", server.url, "--listen", "0.5")
            self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
            self.assertIn("--raw", r.stdout)
            self.assertNotIn("REFUSED:", r.stdout)
            self.assertTrue(wait_until(lambda: "overlay_show id=q_raw" in server.log_text()),
                            server.log_text()[-2000:])
        finally:
            server.stop()

    def test_example_quiz_auto_answered_in_process_replay(self):
        r = run_cli("example", "quiz", "--replay", "--listen", "2")
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        answers = [ln for ln in r.stdout.splitlines()
                   if ln.startswith("<- ") and "overlay_answer" in ln and '"q_014"' in ln]
        self.assertTrue(answers, r.stdout[-3000:])
        self.assertIn('"choice":0', answers[0])
        self.assertRegex(answers[0], r"^<- t=\d")
        self.assertNotIn("!! ", r.stdout)

    def test_json_mode_stdout_is_received_lines_only(self):
        r = run_cli("example", "quiz", "--replay", "--listen", "1.5", "--json")
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        lines = [ln for ln in r.stdout.splitlines() if ln.strip()]
        self.assertTrue(lines, r.stderr[-2000:])
        for ln in lines:
            json.loads(ln)  # every stdout line is a received JSON line
        self.assertIn("-> ", r.stderr)

    def test_scenario_quiz_answer_with_and_without_auto_answer(self):
        sc = oc.load_scenario(oc.SCENARIOS_DIR / "quiz_answer.json")
        for st in sc["steps"]:
            if "expect" in st:
                st["timeout_s"] = 2
        with tempfile.TemporaryDirectory() as d:
            path = Path(d) / "quiz_answer_short.json"
            path.write_text(json.dumps(sc), encoding="utf-8")
            for auto, want in ((True, 0), (False, 1)):
                with self.subTest(auto_answer=auto):
                    args = ["--speed", "10", "--loop"] + (["--auto-answer"] if auto else [])
                    server = ServerProcess(SAMPLE, *args)
                    try:
                        r = run_cli("scenario", str(path), "--url", server.url, "--listen", "0")
                    finally:
                        server.stop()
                    self.assertEqual(r.returncode, want, r.stdout + r.stderr)
                    self.assertIn("expect met" if auto else "expect NOT met", r.stdout)


# ---- fake_c against an in-process replay ------------------------------------------------------------

class FakeCTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        import fake_c
        from conformance import kit
        cls.fake_c, cls.kit = fake_c, kit

    def run_fake(self, session, duration=4.5):
        lines = []

        async def go():
            async with self.kit.replay_in_process(session, speed=10.0, loop=True, auto_answer=True) as h:
                return await self.fake_c.run(h.url, duration=duration, out=lines.append)

        return asyncio.run(go()), lines

    def test_practice_caption_and_quiz(self):
        # Sample at speed 10: talk_end at 1.69 s, step_complete:transfer_out at 3.05 s, end at 5.9 s.
        state, lines = self.run_fake(SAMPLE)
        text = "\n".join(lines)
        self.assertIn("TEST STAND-IN", text)
        self.assertEqual(state["mode"], "practice")
        self.assertEqual(state["talk_ends"], 1, text)
        self.assertEqual(state["captions_sent"], 1, text)
        self.assertEqual(state["quizzes_sent"], 1, text)
        answer_ids = [a.get("id") for a in state["answers"]]
        self.assertIn("q_fake_001", answer_ids, text)
        for a in state["answers"]:
            self.assertEqual(oc.check_reply(a), [], a)
        sent = [json.loads(ln[3:]) for ln in lines if ln.startswith("-> ")]
        self.assertEqual(len(sent), 2, text)
        for obj in sent:
            self.assertEqual(oc.validate_command(obj)[0], [], obj)
        self.assertEqual([o["kind"] for o in sent], ["caption", "quiz"])

    def test_assessed_caption_but_no_quiz(self):
        with tempfile.TemporaryDirectory() as d:
            src = SAMPLE.read_text(encoding="utf-8").splitlines()
            head = json.loads(src[0])
            head["mode"] = "assessed"
            path = Path(d) / "s_assessed.jsonl"
            path.write_text("\n".join([json.dumps(head)] + src[1:]) + "\n", encoding="utf-8")
            state, lines = self.run_fake(path)
        text = "\n".join(lines)
        self.assertEqual(state["mode"], "assessed")
        self.assertEqual(state["captions_sent"], 1, text)
        self.assertEqual(state["quizzes_sent"], 0, text)
        self.assertNotIn("q_fake_001", [a.get("id") for a in state["answers"]])
        self.assertIn("assessed", text)


if __name__ == "__main__":
    unittest.main()
