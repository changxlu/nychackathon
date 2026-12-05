"""Tests that run the overlay and voice conformance suite (unity/tools/conformance) in-process
against replay_server.py, plus "teeth" tests that prove key cases fail on a broken server.
Run from the repo root:

    python3 -m unittest discover -s unity/tools/tests -v

Standard library + websockets only. Every server binds 127.0.0.1 on a port picked by the OS
(never 8765). Unity is never started. Total run time is about a minute: the full suite plays
the sample session at speed 10, so a few cases wait for real seconds.
"""
import asyncio
import json
import logging
import subprocess
import sys
import unittest
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[1]
REPO_ROOT = TOOLS.parents[1]
sys.path.insert(0, str(TOOLS))

from websockets.asyncio.server import serve  # noqa: E402

from conformance import kit  # noqa: E402

RUN_PY = TOOLS / "conformance" / "run.py"
LATE_JOINER = "robust_late_joiner_header_first"
FAST = 1.0  # capture seconds for event_stream_contract2 (default 5) to keep the file quick

OVERLAY = ["overlay_show_clear_quiz", "overlay_show_clear_hint", "overlay_show_clear_label",
           "overlay_show_clear_caption", "overlay_anchor_null", "overlay_anchor_structure",
           "overlay_highlight_list", "overlay_ttl_expiry", "overlay_pause_true",
           "overlay_contract_examples"]
ROBUSTNESS = ["robust_unknown_cmd_ignored", "robust_malformed_json_survived",
              "robust_binary_frame_ignored", "robust_two_clients", "robust_client_drop_isolated",
              LATE_JOINER]
EVENTS = ["event_overlay_answer_shape", "event_talk_start_end", "event_stream_contract2",
          "event_header_shape"]
GROUPS = {"overlay": OVERLAY, "robustness": ROBUSTNESS, "events": EVENTS}
ALL_CASES = OVERLAY + ROBUSTNESS + EVENTS

# Keep handler tracebacks from the tiny servers below out of the test output.
logging.getLogger("websockets.server").setLevel(logging.CRITICAL)


def table(results):
    return "\n".join(f"{r.name:<34} {r.group:<11} {r.status:<6} {r.seconds:>6.2f}s  {r.detail}"
                     for r in results)


def run_cli(*args, timeout=90):
    return subprocess.run([sys.executable, str(RUN_PY), *args], cwd=str(REPO_ROOT),
                          capture_output=True, text=True, timeout=timeout)


async def against(handler, names, target="replay"):
    """Serve `handler` on an OS-picked port and run the named cases against it."""
    async with serve(handler, "127.0.0.1", 0) as server:
        port = server.sockets[0].getsockname()[1]
        return await kit.run_cases(f"ws://127.0.0.1:{port}", names=names, target=target)


def one(results, name):
    hits = [r for r in results if r.name == name]
    assert len(hits) == 1, f"expected one result for {name}, got {table(results)}"
    return hits[0]


# ---- registry -------------------------------------------------------------------------------

class TestRegistry(unittest.TestCase):
    def test_cases_load_without_import_failures(self):
        failures = kit.load_cases()
        self.assertEqual([], [f"{r.name}: {r.detail}" for r in failures])

    def test_exactly_the_twenty_named_cases(self):
        kit.load_cases()
        self.assertEqual(sorted(ALL_CASES), sorted(kit.CASES))
        self.assertEqual(20, len(kit.CASES))
        for group, names in GROUPS.items():
            for name in names:
                self.assertEqual(group, kit.CASES[name].group, name)

    def test_every_case_has_a_one_line_doc(self):
        kit.load_cases()
        for name, info in kit.CASES.items():
            self.assertTrue(info.doc.strip(), f"{name} has no docstring")
            self.assertTrue((info.func.__doc__ or "").strip(), name)

    def test_duplicate_case_name_is_refused(self):
        kit.load_cases()
        with self.assertRaises(ValueError):
            @kit.case(ALL_CASES[0], group="overlay")
            async def dup(ctx):
                "Duplicate."


# ---- full suite against the in-process replay -----------------------------------------------

class TestSuiteOnReplay(unittest.TestCase):
    def run_suite(self, late_header):
        async def go():
            async with kit.replay_in_process(late_header=late_header) as h:
                return await kit.run_cases(h.url, target="replay", server=h.replay, duration=FAST)
        return asyncio.run(go())

    def test_every_case_passes_on_replay(self):
        results = self.run_suite(late_header=True)
        self.assertEqual(sorted(ALL_CASES), sorted(r.name for r in results), table(results))
        bad = [r for r in results if r.status != "pass"]
        self.assertEqual([], bad, "\n" + table(results))

    def test_like_unity_only_late_joiner_fails(self):
        # late_header False is what Unity's TelemetryHub does today: no header for a late joiner.
        results = self.run_suite(late_header=False)
        failed = [r.name for r in results if r.status == "fail"]
        self.assertEqual([LATE_JOINER], failed, "\n" + table(results))
        self.assertIn("header", one(results, LATE_JOINER).detail)
        others = [r for r in results if r.name != LATE_JOINER and r.status != "pass"]
        self.assertEqual([], others, "\n" + table(results))


# ---- teeth: broken servers must make the matching case fail ---------------------------------

def is_quiz_show(o):
    return isinstance(o, dict) and o.get("cmd") == "overlay_show" and o.get("kind") == "quiz"


class TestTeeth(unittest.TestCase):
    """Each case is run once against a well-behaved tiny server (control: pass) and once against
    one that breaks the contract in a single way (must fail)."""

    def unknown_cmd_server(self, close_on_unknown):
        async def handler(ws):
            async for msg in ws:
                try:
                    o = json.loads(msg)
                except (TypeError, ValueError):
                    continue
                if close_on_unknown and isinstance(o, dict) and \
                        o.get("cmd") not in ("overlay_show", "overlay_clear"):
                    await ws.close()
                    return
        return handler

    def test_unknown_cmd_control_passes(self):
        results = asyncio.run(against(self.unknown_cmd_server(False), ["robust_unknown_cmd_ignored"],
                                      target="unity"))
        self.assertEqual("pass", one(results, "robust_unknown_cmd_ignored").status, table(results))

    def test_unknown_cmd_disconnect_fails(self):
        results = asyncio.run(against(self.unknown_cmd_server(True), ["robust_unknown_cmd_ignored"],
                                      target="unity"))
        r = one(results, "robust_unknown_cmd_ignored")
        self.assertEqual("fail", r.status, table(results))
        self.assertIn("unknown cmd", r.detail)

    def talk_server(self, start_line):
        async def handler(ws):
            await ws.send(start_line)
            await ws.send('{"t":3.0,"event":"talk_end"}')
            async for _ in ws:
                pass
        return handler

    def test_talk_control_passes(self):
        results = asyncio.run(against(self.talk_server('{"t":1.0,"event":"talk_start"}'),
                                      ["event_talk_start_end"]))
        self.assertEqual("pass", one(results, "event_talk_start_end").status, table(results))

    def test_talk_start_extra_key_fails(self):
        results = asyncio.run(against(self.talk_server('{"t":1.0,"event":"talk_start","tool":"hook"}'),
                                      ["event_talk_start_end"]))
        r = one(results, "event_talk_start_end")
        self.assertEqual("fail", r.status, table(results))
        self.assertIn("tool", r.detail)

    def answer_server(self, choice):
        async def handler(ws):
            async for msg in ws:
                try:
                    o = json.loads(msg)
                except (TypeError, ValueError):
                    continue
                if is_quiz_show(o):
                    await ws.send(json.dumps({"t": 2.0, "event": "overlay_answer",
                                              "id": o["id"], "choice": choice}))
        return handler

    def test_answer_control_passes(self):
        results = asyncio.run(against(self.answer_server(0), ["event_overlay_answer_shape"]))
        self.assertEqual("pass", one(results, "event_overlay_answer_shape").status, table(results))

    def test_answer_negative_choice_fails(self):
        results = asyncio.run(against(self.answer_server(-1), ["event_overlay_answer_shape"]))
        r = one(results, "event_overlay_answer_shape")
        self.assertEqual("fail", r.status, table(results))
        self.assertIn("choice", r.detail)

    def test_answer_bool_choice_fails(self):
        results = asyncio.run(against(self.answer_server(True), ["event_overlay_answer_shape"]))
        self.assertEqual("fail", one(results, "event_overlay_answer_shape").status, table(results))

    def test_late_joiner_without_header_fails(self):
        # Streams pose-like lines and never a header, like Unity for a client joining mid-task.
        async def handler(ws):
            t = 5.0
            while True:
                await ws.send(json.dumps({"t": round(t, 3), "tool": "grasper_L", "pos": [0, 0.1, 0],
                                          "rot": [0, 0, 0, 1], "jaw": 0.5, "contact": None,
                                          "force": None}))
                t += 1 / 30
                await asyncio.sleep(1 / 30)
        results = asyncio.run(against(handler, [LATE_JOINER]))
        self.assertEqual("fail", one(results, LATE_JOINER).status, table(results))

    def test_not_listening_gives_fail_rows_not_a_crash(self):
        # Port 1 on localhost: nothing listens. Every selected case fails with a reason.
        results = asyncio.run(kit.run_cases("ws://127.0.0.1:1", names=["overlay"], target="unity"))
        self.assertEqual(len(OVERLAY), len(results))
        self.assertTrue(all(r.status == "fail" and "cannot connect" in r.detail for r in results),
                        table(results))


# ---- run.py command line --------------------------------------------------------------------

class TestRunCli(unittest.TestCase):
    def test_replay_json_all_pass(self):
        p = run_cli("--replay", "--json", "--duration", str(FAST))
        self.assertEqual(0, p.returncode, p.stdout + p.stderr)
        out = json.loads(p.stdout)
        self.assertTrue(out["ok"])
        self.assertEqual("replay", out["target"])
        self.assertEqual(0, out["counts"]["fail"], p.stdout)
        self.assertEqual(20, out["counts"]["pass"], p.stdout)
        self.assertEqual(sorted(ALL_CASES), sorted(r["name"] for r in out["results"]))
        for r in out["results"]:
            self.assertEqual({"name", "group", "status", "seconds", "detail"}, set(r))

    def test_like_unity_json_one_fail(self):
        # The full suite with late_header False is covered in-process above; robustness is enough here.
        p = run_cli("--replay", "--like-unity", "--json", "-k", "robustness")
        self.assertEqual(1, p.returncode, p.stdout + p.stderr)
        out = json.loads(p.stdout)
        self.assertFalse(out["ok"])
        self.assertEqual(1, out["counts"]["fail"], p.stdout)
        failed = [r["name"] for r in out["results"] if r["status"] == "fail"]
        self.assertEqual([LATE_JOINER], failed)

    def test_list_prints_all_names(self):
        p = run_cli("--list", timeout=30)
        self.assertEqual(0, p.returncode, p.stderr)
        for name in ALL_CASES:
            self.assertIn(name, p.stdout)

    def test_cannot_connect_exits_2(self):
        p = run_cli("--url", "ws://127.0.0.1:1", timeout=30)
        self.assertEqual(2, p.returncode, p.stdout + p.stderr)
        self.assertIn("cannot connect", p.stderr)

    def test_only_overlay_group(self):
        p = run_cli("-k", "overlay", "--replay")
        self.assertEqual(0, p.returncode, p.stdout + p.stderr)
        for name in OVERLAY:
            self.assertIn(name, p.stdout)
        for name in ROBUSTNESS + EVENTS:
            self.assertNotIn(name, p.stdout)
        self.assertIn("10 pass, 0 fail", p.stdout)

    def test_unknown_case_name_exits_2(self):
        p = run_cli("-k", "no_such_case", "--replay", timeout=30)
        self.assertEqual(2, p.returncode, p.stdout + p.stderr)


if __name__ == "__main__":
    unittest.main()
