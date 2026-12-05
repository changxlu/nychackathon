"""Live link: task_launch command, the app's launch route, and a round trip over a real socket."""
import asyncio
import json
import os
import threading
import time
import unittest
from unittest import mock
import urllib.error
import urllib.request

from pathlib import Path

from edu.app.live import LaunchError, LiveBridge, launch_command
from edu.app.server import make_server

TASKS = ["chole_cvs", "fls_peg_transfer"]


def call(port, path, payload=None):
    data = None if payload is None else json.dumps(payload).encode()
    request = urllib.request.Request(f"http://127.0.0.1:{port}{path}", data=data,
                                     headers={"Content-Type": "application/json"} if data else {})
    try:
        with urllib.request.urlopen(request, timeout=5) as response:
            return response.status, json.loads(response.read())
    except urllib.error.HTTPError as err:
        return err.code, json.loads(err.read())


class LaunchCommand(unittest.TestCase):
    def test_shape(self):
        self.assertEqual(launch_command("chole_cvs", "case_001", "practice", "u_01", TASKS),
                         {"cmd": "task_launch", "task_id": "chole_cvs", "case_id": "case_001",
                          "mode": "practice", "user_id": "u_01"})

    def test_refuses_bad_values(self):
        for args in [("nope", "case_001", "practice", "u_01"), ("chole_cvs", "../x", "practice", "u_01"),
                     ("chole_cvs", "case_001", "exam", "u_01"), ("chole_cvs", "case_001", "practice", "a b"),
                     ("chole_cvs", None, "practice", "u_01"), ("chole_cvs", "case_001", "practice", None)]:
            with self.assertRaises(LaunchError):
                launch_command(*args, TASKS)


class Routes(unittest.TestCase):
    def serve(self, live=None):
        server = make_server(0, quiet=True, live=live)
        threading.Thread(target=server.serve_forever, daemon=True).start()
        self.addCleanup(server.server_close)
        self.addCleanup(server.shutdown)
        return server.server_address[1]

    def test_off_by_default(self):
        port = self.serve()
        self.assertEqual(call(port, "/api/live"), (200, {"enabled": False}))
        self.assertEqual(call(port, "/api/launch", {"task_id": "fls_peg_transfer"})[0], 409)

    def test_launch_without_simulator(self):
        port = self.serve(LiveBridge("ws://127.0.0.1:9"))  # never started: not connected
        ok = {"task_id": "fls_peg_transfer", "case_id": "case_000", "mode": "practice", "user_id": "u_01"}
        self.assertEqual(call(port, "/api/launch", ok)[0], 503)
        self.assertEqual(call(port, "/api/launch", dict(ok, mode="exam"))[0], 400)
        self.assertEqual(call(port, "/api/launch", [1])[0], 400)
        chole = dict(ok, task_id="chole_cvs")  # case_002 has no cystic duct or artery
        self.assertEqual(call(port, "/api/launch", dict(chole, case_id="case_001"))[0], 503)
        status, body = call(port, "/api/launch", dict(chole, case_id="case_002"))
        self.assertEqual(status, 400)
        self.assertIn("case_001, case_004", body["error"])
        # card switches travel with the launch; help cannot be switched on for an assessed attempt
        self.assertEqual(call(port, "/api/launch", dict(ok, level="guided", settings={"quiz": False}))[0], 503)
        self.assertEqual(call(port, "/api/launch", dict(ok, settings={"nope": True}))[0], 400)
        self.assertEqual(call(port, "/api/launch", dict(ok, mode="assessed", settings={"hints": True}))[0], 400)
        self.assertEqual(call(port, "/api/nope", ok)[0], 404)


class RoundTrip(unittest.TestCase):
    def test_launch_reaches_simulator_and_task_end_is_seen(self):
        try:
            import websockets
        except ImportError:
            self.skipTest("websockets is not installed")
        import tempfile
        got, ready, port = [], threading.Event(), []

        async def simulator():
            async def handler(ws):
                async for frame in ws:
                    command = json.loads(frame)
                    got.append(command)
                    if command.get("cmd") == "task_launch":
                        await ws.send(json.dumps(dict({k: v for k, v in command.items() if k != "cmd"},
                                                      reply="task_launch", accepted=True)))
                        await ws.send(json.dumps({"schema_version": 1, "session_id": "s_live", "user_id": command["user_id"],
                                                  "task_id": command["task_id"], "case_id": command["case_id"],
                                                  "mode": command["mode"]}))
                        await ws.send('{"t":0,"event":"task_start"}')
                        await ws.send('{not json')
                        await ws.send('{"t":1.5,"event":"task_end"}')
            async with websockets.serve(handler, "127.0.0.1", 0) as server:
                port.append(server.sockets[0].getsockname()[1])
                ready.set()
                await stop.wait()

        loop = asyncio.new_event_loop()
        stop = asyncio.Event()
        thread = threading.Thread(target=loop.run_until_complete, args=(simulator(),), daemon=True)
        thread.start()
        self.assertTrue(ready.wait(5))
        with tempfile.TemporaryDirectory() as folder:
            bridge = LiveBridge(f"ws://127.0.0.1:{port[0]}", log_dir=folder, retry_s=0.1)
            bridge.start()
            try:
                self.wait(lambda: bridge.status()["connected"])
                self.assertTrue(bridge.launch(launch_command("fls_peg_transfer", "case_000", "practice", "u_07", TASKS)))
                self.wait(lambda: bridge.status()["phase"] == "finished")
                status = bridge.status()
                self.assertEqual((status["session_id"], status["task_id"], status["mode"]),
                                 ("s_live", "fls_peg_transfer", "practice"))
                self.assertEqual(got[0]["cmd"], "task_launch")
                self.assertEqual(got[0]["user_id"], "u_07")
                self.assertEqual(status["launch_reply"], {"accepted": True})
            finally:
                bridge.stop()
                loop.call_soon_threadsafe(stop.set)
                thread.join(5)

    def launched(self, folder, sent=None):
        bridge = LiveBridge(log_dir=folder)
        bridge._state["connected"] = True
        bridge._send = lambda commands: (sent if sent is not None else []).extend(commands) or True
        command = launch_command("chole_cvs", "case_001", "practice", "u_07", TASKS)
        self.assertTrue(bridge.launch(command))
        return bridge, {k: command[k] for k in ("task_id", "case_id", "mode", "user_id")}

    def test_launch_reply_accepted_then_header(self):
        import tempfile
        with tempfile.TemporaryDirectory() as folder:
            bridge, echo = self.launched(folder)
            self.assertEqual((bridge.status()["phase"], bridge.status()["launch_reply"]), ("launched", None))
            bridge._handle(json.dumps(dict(echo, reply="task_launch", accepted=True)))
            self.assertEqual((bridge.status()["phase"], bridge.status()["launch_reply"]), ("accepted", {"accepted": True}))
            self.assertIsNone(bridge.session.attending)  # the reply is not telemetry and starts no session
            bridge._handle(json.dumps(dict(echo, schema_version=1, session_id="s_live")))
            self.assertEqual((bridge.status()["phase"], bridge.status()["session_from_launch"]), ("ready", True))
            self.assertEqual(len(bridge.session.attending.log), 1)  # only the overlay log's own first line

    def test_launch_reply_refused_with_each_reason(self):
        import tempfile
        from edu.app.live import REFUSAL_REASONS
        for reason in REFUSAL_REASONS:
            with tempfile.TemporaryDirectory() as folder:
                bridge, echo = self.launched(folder)
                partial = {} if reason == "bad_request" else echo  # a refusal may echo only some values
                bridge._handle(json.dumps(dict(partial, reply="task_launch", accepted=False, reason=reason)))
                status = bridge.status()
                self.assertEqual((status["phase"], status["launch_reply"]),
                                 ("refused", {"accepted": False, "reason": reason}))
                self.assertIsNone(bridge.session.attending)

    def test_malformed_or_foreign_replies_are_ignored(self):
        import tempfile
        with tempfile.TemporaryDirectory() as folder:
            bridge, echo = self.launched(folder)
            for line in (dict(echo, reply="task_launch", accepted=False, reason="busy"),       # not in the closed list
                         dict(echo, reply="task_launch", accepted=False),
                         dict(echo, reply="task_launch", accepted="yes"),
                         dict(echo, reply="task_launch", accepted=True, reason="task_running"),
                         dict(echo, reply="task_launch", accepted=True, user_id="someone_else"),  # another launch
                         dict(reply="task_launch", accepted=True),                               # accepted echoes all four
                         dict(echo, reply="task_launch", accepted=True, session_id="s_x"),       # no other key is allowed
                         dict(echo, reply="task_launch", accepted=True, t=99.0),
                         dict(echo, reply="task_launch", accepted=False, reason="task_running", user_id=None),
                         dict(echo, reply="overlay_show", accepted=True), ["reply"], "reply"):
                bridge._handle(json.dumps(line))
                self.assertEqual((bridge.status()["phase"], bridge.status()["launch_reply"]), ("launched", None), line)
            bridge._handle(json.dumps(dict(echo, reply="task_launch", accepted=False, reason="task_running")))
            bridge._handle(json.dumps(dict(echo, reply="task_launch", accepted=True)))  # the first answer stands
            self.assertEqual(bridge.status()["launch_reply"], {"accepted": False, "reason": "task_running"})
            self.assertIsNone(bridge.session.attending)  # a reply never starts a session, whatever it carries
            self.assertEqual(list(Path(folder).iterdir()), [])
            idle = LiveBridge(log_dir=folder)  # nothing was launched: a reply has nothing to answer
            idle._handle(json.dumps(dict(echo, reply="task_launch", accepted=True)))
            self.assertEqual((idle.status()["phase"], idle.status()["launch_reply"]), ("idle", None))

    def test_launch_during_a_task_is_refused_and_the_running_task_is_not_mistaken_for_it(self):
        import tempfile
        with tempfile.TemporaryDirectory() as folder:
            bridge, echo = self.launched(folder)
            for frame in (dict(echo, reply="task_launch", accepted=True), dict(echo, schema_version=1, session_id="s_one"),
                          {"t": 0, "event": "task_start"}):
                bridge._handle(json.dumps(frame))
            self.assertEqual((bridge.status()["phase"], bridge.status()["session_from_launch"]), ("running", True))
            second = launch_command("chole_cvs", "case_004", "assessed", "u_08", TASKS)
            self.assertTrue(bridge.launch(second))
            self.assertEqual(bridge.status()["phase"], "running")  # the task goes on
            bridge._handle(json.dumps(dict({k: v for k, v in second.items() if k != "cmd"},
                                           reply="task_launch", accepted=False, reason="task_running")))
            status = bridge.status()
            self.assertEqual((status["phase"], status["launch_reply"]),
                             ("running", {"accepted": False, "reason": "task_running"}))
            bridge._handle('{"t":9,"event":"task_end"}')
            status = bridge.status()
            self.assertEqual((status["phase"], status["session_id"], status["user_id"], status["case_id"]),
                             ("finished", "s_one", "u_07", "case_001"))
            self.assertIs(status["session_from_launch"], False)  # the finished session is not the second launch

    def test_a_session_started_in_the_simulator_is_not_from_a_launch(self):
        import tempfile
        with tempfile.TemporaryDirectory() as folder:
            bridge = LiveBridge(log_dir=folder)
            bridge._handle('{"schema_version":1,"session_id":"s_f2","user_id":"u_01","task_id":"chole_cvs",'
                           '"case_id":"case_001","mode":"practice"}')
            self.assertEqual((bridge.status()["phase"], bridge.status()["session_from_launch"]), ("ready", False))

    def test_a_line_with_reply_is_never_telemetry_for_the_standalone_attending(self):
        import tempfile
        from edu.attending.runner import Session
        with tempfile.TemporaryDirectory() as folder:
            session = Session(folder, echo=lambda *_: None)
            header = {"schema_version": 1, "session_id": "s_r", "user_id": "u", "task_id": "chole_cvs",
                      "case_id": "case_001", "mode": "practice"}
            self.assertEqual(session.handle(json.dumps(dict(header, reply="task_launch", accepted=True))), [])
            self.assertIsNone(session.attending)
            session.handle(json.dumps(header))
            session.handle('{"t":0,"event":"task_start"}')
            before = session.attending.t
            session.handle('{"reply":"task_launch","accepted":true,"t":500}')
            self.assertEqual(session.attending.t, before)

    def test_no_reply_is_reported_and_a_late_header_is_still_followed(self):
        import tempfile
        with tempfile.TemporaryDirectory() as folder, mock.patch("edu.app.live.REPLY_WAIT_S", 0.0):
            bridge, echo = self.launched(folder)
            time.sleep(0.01)
            status = bridge.status()
            self.assertEqual((status["phase"], status["launch_reply"]),
                             ("launched", {"accepted": None, "reason": "no_reply"}))
            bridge._handle(json.dumps(dict(echo, schema_version=1, session_id="s_old_build")))
            self.assertEqual((bridge.status()["phase"], bridge.status()["session_id"]), ("ready", "s_old_build"))
            bridge.launch(launch_command("chole_cvs", "case_004", "assessed", "u_08", TASKS))
            self.assertIsNone(bridge._state["launch_reply"])  # a new launch starts with no answer

    def test_contract_examples_match_the_schema(self):
        try:
            import jsonschema
        except ImportError:
            self.skipTest("jsonschema is not installed")
        from pathlib import Path
        repo = Path(__file__).resolve().parents[2]
        check = jsonschema.Draft202012Validator(json.loads((repo / "contracts" / "commands.schema.json").read_text()))
        launch = launch_command("chole_cvs", "case_001", "practice", "u_01", TASKS)
        echo = {k: v for k, v in launch.items() if k != "cmd"}
        valid = [launch, dict(echo, reply="task_launch", accepted=True),
                 dict(echo, reply="task_launch", accepted=False, reason="task_running"),
                 {"reply": "task_launch", "accepted": False, "reason": "bad_request"},
                 {"cmd": "overlay_clear", "id": "q_014"}]
        from edu.attending import attending_for
        attending = attending_for({"schema_version": 1, "session_id": "s", "user_id": "u", "task_id": "chole_cvs",
                                   "case_id": "case_001", "mode": "practice"})
        attending.feed({"t": 0.0, "event": "task_start"})
        for step in ("retract_gallbladder", "clear_triangle"):
            valid += attending.feed({"t": 1.0, "event": f"step_complete:{step}"})
        valid += attending.ask("when can I clip?")
        self.assertTrue(any(c.get("cmd") == "overlay_show" for c in valid))
        for message in valid:
            self.assertEqual([e.message for e in check.iter_errors(message)], [], message)
        self.assertTrue(check.is_valid({"cmd": "overlay_show", "id": "c", "kind": "caption", "text": "x", "ttl_s": 0}))
        for message in ({"cmd": "overlay_show", "id": "q", "kind": "quiz", "text": "x", "options": ["a", "b"], "answer": 0},
                        {"cmd": "overlay_show", "id": "q", "kind": "quiz", "text": "x", "options": ["a"], "t": 3.0},
                        {"cmd": "overlay_show", "id": "c", "kind": "caption", "text": "x", "options": ["a", "b"]},
                        {"cmd": "overlay_show", "id": "q", "kind": "quiz", "text": "x"},
                        dict(echo, reply="task_launch", accepted=True, session_id="s_x"),
                        {"reply": "task_launch", "accepted": True}, {"reply": "task_launch", "accepted": False},
                        dict(echo, reply="task_launch", accepted=False, reason="busy"),
                        dict(launch, mode="exam"), {"t": 0, "event": "task_start"}):
            self.assertFalse(check.is_valid(message), message)

    def test_talk_button_is_tracked_and_a_spoken_answer_is_a_caption(self):
        import tempfile
        with tempfile.TemporaryDirectory() as folder:
            bridge = LiveBridge(log_dir=folder)
            bridge._state["connected"] = True
            sent = []
            bridge._send = lambda commands: sent.extend(commands) or True
            for frame in ('{"schema_version":1,"session_id":"s_talk","user_id":"u_01","task_id":"fls_peg_transfer",'
                          '"case_id":"case_000","mode":"practice"}', '{"t":0,"event":"task_start"}',
                          '{"t":2,"event":"talk_end"}', '{"t":3,"event":"talk_start"}'):
                bridge._handle(frame)
            self.assertEqual((bridge.status()["talking"], bridge.status()["talks"]), (True, 0))  # a stray talk_end is not a question
            bridge._handle('{"t":5,"event":"talk_end"}')
            self.assertEqual((bridge.status()["talking"], bridge.status()["talks"]), (False, 1))
            with mock.patch.dict(os.environ, {}, clear=True):  # no key: the fixed answer
                spoken = bridge.ask("how do I use the controls?", spoken=True)
                typed = bridge.ask("how do I use the controls?")
            self.assertEqual(spoken[-1]["kind"], "caption")  # counted already by talk_start
            self.assertIn(typed[-1]["kind"], ("hint", "caption"))
            self.assertEqual(sent, spoken + typed)

    def wait(self, condition, timeout=5):
        end = time.time() + timeout
        while time.time() < end:
            if condition():
                return
            time.sleep(0.02)
        self.fail("timed out")


if __name__ == "__main__":
    unittest.main()
