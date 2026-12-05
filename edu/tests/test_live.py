"""Live link: task_launch command, the app's launch route, and a round trip over a real socket."""
import asyncio
import json
import threading
import time
import unittest
import urllib.error
import urllib.request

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
            finally:
                bridge.stop()
                loop.call_soon_threadsafe(stop.set)
                thread.join(5)

    def wait(self, condition, timeout=5):
        end = time.time() + timeout
        while time.time() < end:
            if condition():
                return
            time.sleep(0.02)
        self.fail("timed out")


if __name__ == "__main__":
    unittest.main()
