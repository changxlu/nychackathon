"""Live link from the web app to the simulator (Contract 4, `python -m edu.app --live`).

Off by default. With `--live` the app keeps one WebSocket open to the simulator
(ws://localhost:8765), runs the in-task attending on the telemetry it receives,
and can send `task_launch` so a task starts from the Practice page. The
simulator writes the session file itself; the score page reads that file once
`task_end` arrives. If the simulator is not running the app works as before
from recorded sessions (AGENTS.md 2.4, 4.18).

The simulator answers each `task_launch` with a reply (accepted, or refused
with a reason from a closed list; contracts/commands.schema.json). A simulator
that sends no reply is tolerated: after REPLY_WAIT_S the status says so, and a
session header that arrives anyway is still followed.

Needs the `websockets` package (edu/requirements.txt).
"""
from __future__ import annotations

import asyncio
import json
import re
import threading
import time
from pathlib import Path

from edu.attending.engine import match_option
from edu.attending.guide import settings_for
from edu.attending.runner import DEFAULT_URL, Session

MODES = ("practice", "assessed")
CASE_ID = re.compile(r"case_[0-9]{3,}")
USER_ID = re.compile(r"[A-Za-z0-9_\-]{1,40}")
LAUNCH_FIELDS = ("task_id", "case_id", "mode", "user_id")
REFUSAL_REASONS = ("task_running", "unknown_task", "unknown_case", "bad_request")  # closed list, Contract 4
REPLY_WAIT_S = 3.0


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


def parse_launch_reply(line, sent) -> dict | None:
    """The simulator's answer to the `task_launch` in `sent`, or None.

    None for anything that is not a well-formed reply to that launch: another
    kind of line, an unknown reason, or echoed values that differ from what
    was sent. A refusal may echo only some of the four values.
    """
    if not isinstance(line, dict) or line.get("reply") != "task_launch" or not isinstance(sent, dict):
        return None
    if set(line) - {"reply", "accepted", "reason", *LAUNCH_FIELDS}:
        return None  # the schema allows no other key
    accepted = line.get("accepted")
    if accepted is True:
        if "reason" in line or any(line.get(field) != sent.get(field) for field in LAUNCH_FIELDS):
            return None
        return {"accepted": True}
    if accepted is False:
        if line.get("reason") not in REFUSAL_REASONS:
            return None
        if any(field in line and line[field] != sent.get(field) for field in LAUNCH_FIELDS):
            return None
        return {"accepted": False, "reason": line["reason"]}
    return None


class LiveBridge:
    """One background connection to the simulator; safe to call from request threads."""

    def __init__(self, url=DEFAULT_URL, log_dir=None, quiz_dir=None, assets_dir=None, retry_s=2.0, echo=None):
        self.url, self.retry_s = url, retry_s
        self.session = Session(log_dir or Path("sessions"), quiz_dir, assets_dir, echo=echo or (lambda *_: None))
        self._lock = threading.Lock()
        self._state = {"connected": False, "session_id": None, "task_id": None, "mode": None,
                       "user_id": None, "case_id": None, "session_from_launch": None,
                       "phase": "idle", "launch_sent": None, "launch_reply": None, "talking": False, "talks": 0,
                       "settings": None}
        self._launch_at = None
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
            state = dict(self._state, enabled=True, url=self.url)
            waited = time.monotonic() - self._launch_at if self._launch_at is not None else 0.0
        if (state["connected"] and state["launch_sent"] is not None and state["launch_reply"] is None
                and state["phase"] in ("launched", "running") and waited > REPLY_WAIT_S):
            # Not a contract reason: the simulator said nothing (launch flag off, or a build without it).
            state["launch_reply"] = {"accepted": None, "reason": "no_reply"}
        return state

    def launch(self, command: dict, level=None, overrides=None) -> bool:
        """Queue a task_launch. False if the simulator is not connected.

        `level` and `overrides` are the card switches for the session this
        starts (edu/attending/guide.py). They stay on C's side: the command
        sent to the simulator is unchanged."""
        if not self._send([command]):
            return False
        with self._lock:
            self.session.level, self.session.overrides = level, overrides
            self._state["settings"] = settings_for(command["mode"], level, overrides)
            self._state["launch_sent"] = {k: command[k] for k in LAUNCH_FIELDS}
            self._state["launch_reply"] = None
            self._state["session_from_launch"] = False  # until a header for this launch arrives
            if self._state["phase"] != "running":  # mid-task the simulator refuses, and the task goes on
                self._state["phase"] = "launched"  # so a finished earlier task is not mistaken for this one
            self._launch_at = time.monotonic()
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
            keep_words = bool(attending and attending.settings.get("transcript"))
            card = (attending.active or {}).get("card") if attending else None
            # Spoken words that pick an option of the card on screen are an answer, not a question.
            answers_card = bool(spoken and card and card.get("options")
                                and match_option(question, card["options"]) is not None)
        reply, tags = None, None
        if context is not None and question.strip():
            try:
                from edu.judge.claude import responder, tag_words
                if spoken and keep_words:
                    tags = tag_words(question.strip())  # only tags from the closed list are kept
                model = None if answers_card else responder(faq)
                reply = model.answer(question.strip(), context) if model else None
            except Exception:
                reply = None
        with self._lock:
            commands = self.session.ask(question, spoken=spoken, model_reply=reply, tags=tags)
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
                sent = self._state["launch_sent"]
                self._state.update(session_id=line.get("session_id"), task_id=line.get("task_id"),
                                   mode=line.get("mode"), user_id=line.get("user_id"), case_id=line.get("case_id"),
                                   phase="ready",
                                   # True only when this session is the one the app asked for
                                   session_from_launch=bool(sent) and all(line.get(f) == sent[f] for f in LAUNCH_FIELDS))
            elif line.get("event") == "task_start":
                self._state["phase"] = "running"
            elif line.get("event") == "task_end":
                self._state.update(phase="finished", talking=False)
            elif line.get("event") == "talk_start":
                self._state["talking"] = True  # the page starts listening on this
            elif line.get("event") == "talk_end" and self._state["talking"]:
                self._state.update(talking=False, talks=self._state["talks"] + 1)

    def note_reply(self, line: dict) -> None:
        """Record the simulator's answer to the last `task_launch`."""
        with self._lock:
            reply = parse_launch_reply(line, self._state["launch_sent"])
            if reply is None or self._state["launch_reply"] is not None:
                return
            self._state["launch_reply"] = reply
            if self._state["phase"] == "launched":  # a running task, or a header that came first, is left alone
                self._state["phase"] = "accepted" if reply["accepted"] else "refused"

    def _handle(self, frame: str) -> list:
        try:
            line = json.loads(frame)
        except (TypeError, ValueError, RecursionError):
            return []
        if isinstance(line, dict) and "reply" in line:
            # Not telemetry (Contract 4): it never reaches the attending, whatever else it carries.
            self.note_reply(line)
            return []
        self.note(line)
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
                    if self._state["phase"] in ("launched", "accepted", "ready", "running"):
                        self._state.update(phase="idle", talking=False)  # the simulator went away mid-way
                if not self._stop:
                    await asyncio.sleep(self.retry_s)

        self._loop.run_until_complete(main())
