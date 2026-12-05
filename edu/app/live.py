"""Live link from the web app to the simulator (Contract 4, `python -m edu.app --live`).

Off by default. With `--live` the app keeps one WebSocket open to the simulator
(ws://localhost:8765), runs the in-task attending on the telemetry it receives,
and can send `task_launch` so a task starts from the Practice page. The
simulator writes the session file itself; the score page reads that file once
`task_end` arrives. If the simulator is not running the app works as before
from recorded sessions (AGENTS.md 2.4, 4.18).

Needs the `websockets` package (edu/requirements.txt).
"""
from __future__ import annotations

import asyncio
import json
import re
import threading
from pathlib import Path

from edu.attending.runner import DEFAULT_URL, Session

MODES = ("practice", "assessed")
CASE_ID = re.compile(r"case_[0-9]{3,}")
USER_ID = re.compile(r"[A-Za-z0-9_\-]{1,40}")


class LaunchError(ValueError):
    """The launch request cannot be sent as asked."""


def launch_command(task_id, case_id, mode, user_id, task_ids) -> dict:
    """The Contract 4 `task_launch` command, or LaunchError saying what is wrong."""
    if task_id not in task_ids:
        raise LaunchError(f"Unknown task: {task_id!r}.")
    if not isinstance(case_id, str) or not CASE_ID.fullmatch(case_id):
        raise LaunchError("case_id must look like case_001.")
    if mode not in MODES:
        raise LaunchError("mode must be practice or assessed.")
    if not isinstance(user_id, str) or not USER_ID.fullmatch(user_id):
        raise LaunchError("user_id must be letters, digits, dash or underscore.")
    return {"cmd": "task_launch", "task_id": task_id, "case_id": case_id, "mode": mode, "user_id": user_id}


class LiveBridge:
    """One background connection to the simulator; safe to call from request threads."""

    def __init__(self, url=DEFAULT_URL, log_dir=None, quiz_dir=None, assets_dir=None, retry_s=2.0, echo=None):
        self.url, self.retry_s = url, retry_s
        self.session = Session(log_dir or Path("sessions"), quiz_dir, assets_dir, echo=echo or (lambda *_: None))
        self._lock = threading.Lock()
        self._state = {"connected": False, "session_id": None, "task_id": None, "mode": None,
                       "phase": "idle", "launch_sent": None, "talking": False, "talks": 0}
        self._loop = None
        self._outbox = None
        self._stop = False
        self._thread = None

    # ---- called from request threads -------------------------------------------------
    def start(self) -> None:
        self._thread = threading.Thread(target=self._run, name="live-bridge", daemon=True)
        self._thread.start()

    def stop(self) -> None:
        self._stop = True
        if self._loop and self._outbox is not None:
            self._loop.call_soon_threadsafe(self._outbox.put_nowait, None)

    def status(self) -> dict:
        with self._lock:
            return dict(self._state, enabled=True, url=self.url)

    def launch(self, command: dict) -> bool:
        """Queue a task_launch. False if the simulator is not connected."""
        if not self._send([command]):
            return False
        with self._lock:
            self._state["launch_sent"] = {k: command[k] for k in ("task_id", "case_id", "mode", "user_id")}
            self._state["phase"] = "launched"  # so a finished earlier task is not mistaken for this one
        return True

    def ask(self, question: str, spoken: bool = False) -> list:
        """A question for the attending; returns the commands sent.

        The model is asked outside the lock so telemetry and quiz cards keep
        flowing while it thinks (AGENTS.md 4.17). Its text is still filtered
        by the attending, which falls back to the fixed answer.
        """
        question = str(question)[:500]
        with self._lock:
            attending = self.session.attending
            context = attending.context() if attending and attending.mode == "practice" else None
            faq = attending.fixed.faq if attending else []
        reply = None
        if context is not None and question.strip():
            try:
                from edu.judge.claude import responder
                model = responder(faq)
                reply = model.answer(question.strip(), context) if model else None
            except Exception:
                reply = None
        with self._lock:
            commands = self.session.ask(question, spoken=spoken, model_reply=reply)
        return commands if self._send(commands) else []

    def _send(self, commands) -> bool:
        with self._lock:
            connected = self._state["connected"]
        if not connected or self._loop is None:
            return False
        for command in commands:
            self._loop.call_soon_threadsafe(self._outbox.put_nowait, command)
        return True

    # ---- the connection thread -------------------------------------------------------
    def note(self, line) -> None:
        """Track where the session is from one telemetry line."""
        if not isinstance(line, dict):
            return
        with self._lock:
            if "session_id" in line and "task_id" in line:
                self._state.update(session_id=line.get("session_id"), task_id=line.get("task_id"),
                                   mode=line.get("mode"), phase="ready")
            elif line.get("event") == "task_start":
                self._state["phase"] = "running"
            elif line.get("event") == "task_end":
                self._state.update(phase="finished", talking=False)
            elif line.get("event") == "talk_start":
                self._state["talking"] = True  # the page starts listening on this
            elif line.get("event") == "talk_end" and self._state["talking"]:
                self._state.update(talking=False, talks=self._state["talks"] + 1)

    def _handle(self, frame: str) -> list:
        try:
            self.note(json.loads(frame))
        except (TypeError, ValueError, RecursionError):
            return []
        with self._lock:
            try:
                return self.session.handle(frame)
            except Exception:  # one odd line must not end the link
                return []

    def _run(self) -> None:
        try:
            import websockets
        except ImportError:
            with self._lock:
                self._state["phase"] = "no_websockets_package"
            return
        self._loop = asyncio.new_event_loop()
        asyncio.set_event_loop(self._loop)
        self._outbox = asyncio.Queue()

        async def writer(ws):
            while True:
                command = await self._outbox.get()
                if command is None:
                    await ws.close()
                    return
                await ws.send(json.dumps(command, separators=(",", ":")))

        async def main():
            while not self._stop:
                try:
                    async with websockets.connect(self.url) as ws:
                        with self._lock:
                            self._state["connected"] = True
                        task = asyncio.create_task(writer(ws))
                        try:
                            async for frame in ws:
                                if isinstance(frame, str):
                                    for command in self._handle(frame):
                                        await ws.send(json.dumps(command, separators=(",", ":")))
                        finally:
                            task.cancel()
                except (OSError, websockets.exceptions.WebSocketException):
                    pass
                with self._lock:
                    self._state["connected"] = False
                if not self._stop:
                    await asyncio.sleep(self.retry_s)

        self._loop.run_until_complete(main())
