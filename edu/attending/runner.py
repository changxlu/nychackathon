"""Connect the attending to the simulator's WebSocket (Contract 2 and 4).

    python -m edu.attending                          # ws://localhost:8765
    python -m edu.attending --ask                    # also answer questions typed here
    python -m edu.attending --url ws://localhost:8791 --once

Reads telemetry lines, sends `overlay_show` and `overlay_clear`, and writes the
overlay log next to the session file (`sessions/<session_id>.overlay.jsonl`) so
the scorer can count hints and mark quiz answers.

Connect before the task starts: Unity sends the session header only once, at
the start, and without it this stays silent. If the socket is down it keeps
retrying, and the task runs without it (AGENTS.md 4.18).

Needs the `websockets` package, the same pinned version B's tools use
(edu/requirements.txt). Everything else in /edu is standard library.
"""
from __future__ import annotations

import argparse
import asyncio
import json
import sys
from pathlib import Path

from .engine import REPO, BankError, attending_for, is_header

DEFAULT_URL = "ws://localhost:8765"  # AGENTS.md 2.4


class Session:
    """The current session's attending plus where its overlay log goes."""

    def __init__(self, log_dir: Path, quiz_dir=None, assets_dir=None, echo=print):
        self.log_dir, self.quiz_dir, self.assets_dir, self.echo = Path(log_dir), quiz_dir, assets_dir, echo
        self.attending = None
        self.level, self.overrides = None, None  # card switches for the next session (guide.settings_for)

    def handle(self, text: str) -> list:
        """One received frame in, commands to send out."""
        try:
            line = json.loads(text)
        except (TypeError, ValueError, RecursionError):
            return []
        if isinstance(line, dict) and "reply" in line:
            return []  # a task_launch reply is not telemetry (Contract 4)
        if is_header(line):
            try:
                self.attending = attending_for(line, self.quiz_dir, self.assets_dir,
                                               level=self.level, overrides=self.overrides)
            except BankError as err:
                self.attending = None
                self.echo(f"# {err}")
                return []
            self.echo(f"# session {line.get('session_id')}: {line.get('task_id')}, {line.get('mode')}, "
                      f"{len(self.attending.cards)} cards in the bank")
            self.save()
            return []
        if self.attending is None:
            return []
        commands = self.attending.feed(line)
        if commands or (isinstance(line, dict) and line.get("event") == "task_end"):
            self.save()
        return commands

    def ask(self, question: str, spoken: bool = False, model_reply=None, tags=None) -> list:
        if self.attending is None:
            self.echo("# no session yet: start the task first")
            return []
        commands = self.attending.ask(question, spoken=spoken, model_reply=model_reply, tags=tags)
        self.save()
        return commands

    def save(self) -> None:
        if self.attending is None or not self.attending.header:
            return
        session_id = str(self.attending.header.get("session_id", ""))
        if not session_id or any(ch in session_id for ch in "/\\.") :
            return
        try:
            self.log_dir.mkdir(parents=True, exist_ok=True)
            (self.log_dir / f"{session_id}.overlay.jsonl").write_text(self.attending.log_text(), encoding="utf-8")
        except OSError as err:
            self.echo(f"# could not write the overlay log: {err}")


async def run(url: str, session: Session, once: bool = False, ask: bool = False, retry_s: float = 2.0) -> None:
    import websockets  # imported here so the rest of /edu needs no extra package

    async def send_all(ws, commands):
        for command in commands:
            await ws.send(json.dumps(command, separators=(",", ":")))
            session.echo(f"> {command['cmd']} {command.get('id')} {command.get('kind', '')} {command.get('text', '')}".rstrip())

    async def typed(ws):
        loop = asyncio.get_running_loop()
        while True:
            question = await loop.run_in_executor(None, sys.stdin.readline)
            if not question:
                return
            await send_all(ws, session.ask(question))

    while True:
        try:
            async with websockets.connect(url) as ws:
                session.echo(f"# connected to {url}")
                reader = asyncio.create_task(typed(ws)) if ask else None
                try:
                    async for frame in ws:
                        if isinstance(frame, str):
                            try:
                                commands = session.handle(frame)
                            except Exception as err:  # one odd line must not end the session
                                session.echo(f"# skipped a line the attending could not use ({type(err).__name__})")
                                continue
                            await send_all(ws, commands)
                finally:
                    if reader:
                        reader.cancel()
            session.echo("# connection closed")
        except (OSError, websockets.exceptions.WebSocketException) as err:
            session.echo(f"# no simulator at {url} ({type(err).__name__}); the task runs without the attending")
        if once:
            return
        await asyncio.sleep(retry_s)


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(prog="python -m edu.attending", description=__doc__.split("\n\n")[0])
    parser.add_argument("--url", default=DEFAULT_URL)
    parser.add_argument("--sessions", type=Path, default=REPO / "sessions", help="folder for overlay logs (default: sessions)")
    parser.add_argument("--quiz", type=Path, help="folder of quiz banks (default: edu/data/quiz)")
    parser.add_argument("--assets", type=Path, help="assets folder (default: assets)")
    parser.add_argument("--ask", action="store_true", help="answer questions typed on this terminal")
    parser.add_argument("--once", action="store_true", help="stop when the connection ends instead of reconnecting")
    args = parser.parse_args(argv)
    try:
        asyncio.run(run(args.url, Session(args.sessions, args.quiz, args.assets), once=args.once, ask=args.ask))
    except KeyboardInterrupt:
        print()
    return 0


if __name__ == "__main__":
    sys.exit(main())
