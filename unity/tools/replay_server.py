#!/usr/bin/env python3
"""Replay a recorded Contract 2 session over WebSocket, standing in for Unity (B is the server).

Usage: replay_server.py <file.jsonl> [--speed X] [--loop] [--port 8765] [--host localhost]
                        [--auto-answer] [--no-wait] [--exit-on-end] [--no-late-header]

- Streams the file's lines verbatim (one JSON object per text frame) to every connected
  client, timed by each line's `t` divided by --speed.
- Playback starts when the first client connects (or at once with --no-wait). A client that
  joins mid-playback first receives the header line, then the live stream from that point.
  Unity itself does NOT resend the header to a client that connects mid-session (TelemetryHub.cs):
  --no-late-header makes this server behave the same way.
- Accepts Contract 4 commands from clients (overlay_show, overlay_clear) and logs them.
  Unknown `cmd` values and malformed messages are logged and ignored, never fatal.
- --auto-answer: replies to overlay_show kind=quiz with an overlay_answer event (choice 0),
  broadcast to all clients, stamped with the current playback `t`. An overlay_clear for the
  same id before the answer is due cancels it.
- --port 0 picks a free port; the real port is printed in the "[serve] ws://host:port" line.
- Ctrl-C (SIGINT) or SIGTERM shuts down cleanly, exit code 0.
"""
import argparse
import asyncio
import json
import logging
import signal
import sys

from websockets.asyncio.server import broadcast, serve
from websockets.exceptions import ConnectionClosed

KNOWN_CMDS = {"overlay_show", "overlay_clear"}
OVERLAY_KINDS = {"quiz", "hint", "label", "caption"}
AUTO_ANSWER_DELAY_S = 0.5


def log(msg):
    print(msg, flush=True)


def load_session(path):
    with open(path, encoding="utf-8") as f:
        raw = [ln.rstrip("\r\n") for ln in f if ln.strip()]
    if not raw:
        raise ValueError("session file is empty")
    header = raw[0]
    try:
        head = json.loads(header)
    except ValueError as e:
        raise ValueError(f"line 1: not valid JSON ({e}) (run validate_session.py)") from None
    if not isinstance(head, dict) or "schema_version" not in head:
        raise ValueError("first line is not a session header (run validate_session.py)")
    timed = []
    for i, line in enumerate(raw[1:], 2):
        try:
            o = json.loads(line)
        except ValueError as e:
            raise ValueError(f"line {i}: not valid JSON ({e}) (run validate_session.py)") from None
        t = o.get("t") if isinstance(o, dict) else None
        if not isinstance(t, (int, float)) or isinstance(t, bool):
            raise ValueError(f"line {i}: missing numeric 't' (run validate_session.py)")
        timed.append((float(t), line))
    return header, timed


class Replay:
    def __init__(self, header, timed, speed, loop, auto_answer, exit_on_end):
        self.header, self.timed = header, timed
        self.speed, self.loop = speed, loop
        self.auto_answer, self.exit_on_end = auto_answer, exit_on_end
        self.clients = set()
        self.first_client = asyncio.Event()
        self.done = asyncio.Event()
        self.playing = False
        self.t_now = 0.0
        self.pending_answers = {}  # overlay id -> timer handle of the auto-answer not sent yet
        self.late_header = True    # send the header to a client that joins mid-playback

    def send_all(self, line):
        broadcast(self.clients, line)

    async def handler(self, ws):
        peer = ws.remote_address
        log(f"[conn] client connected {peer} ({len(self.clients) + 1} total)")
        try:
            # Late joiners still get the header; the first client gets it from play().
            if self.playing and self.late_header:
                await ws.send(self.header)
            self.clients.add(ws)
            self.first_client.set()
            async for msg in ws:
                try:
                    self.on_message(msg)
                except Exception as e:  # a bad frame must never cost the client its connection
                    log(f"[cmd] ignored message that raised {type(e).__name__}: {e}")
        except ConnectionClosed:
            pass
        finally:
            self.clients.discard(ws)
            log(f"[conn] client disconnected {peer} ({len(self.clients)} total)")

    def on_message(self, msg):
        if isinstance(msg, bytes):
            log(f"[cmd] ignored binary frame ({len(msg)} bytes)")
            return
        try:
            o = json.loads(msg)
        except (ValueError, RecursionError) as e:
            log(f"[cmd] ignored non-JSON message: {e}: {msg[:200]!r}")
            return
        if not isinstance(o, dict) or not isinstance(o.get("cmd"), str):
            log(f"[cmd] ignored message without string 'cmd': {msg[:200]}")
            return
        cmd = o["cmd"]
        if cmd not in KNOWN_CMDS:
            log(f"[cmd] ignored unknown cmd {cmd!r}: {msg[:200]}")
            return
        if not isinstance(o.get("id"), str):
            log(f"[cmd] ignored {cmd} without string 'id': {msg[:200]}")
            return
        if cmd == "overlay_show":
            kind = o.get("kind")
            if not isinstance(kind, str) or kind not in OVERLAY_KINDS:
                log(f"[cmd] ignored overlay_show with unknown kind {kind!r}: {msg[:200]}")
                return
            log(f"[cmd] t={self.t_now:.2f} overlay_show id={o['id']} kind={kind} "
                f"anchor={o.get('anchor')} ttl_s={o.get('ttl_s')} text={o.get('text')!r}")
            opts = o.get("options")
            if self.auto_answer and kind == "quiz" and isinstance(opts, list) and opts:
                old = self.pending_answers.pop(o["id"], None)
                if old is not None:
                    old.cancel()
                self.pending_answers[o["id"]] = asyncio.get_running_loop().call_later(
                    AUTO_ANSWER_DELAY_S, self.answer, o["id"])
        else:
            log(f"[cmd] t={self.t_now:.2f} overlay_clear id={o['id']}")
            pending = self.pending_answers.pop(o["id"], None)
            if pending is not None:
                pending.cancel()
                log(f"[auto] {o['id']} cleared before it was answered: no overlay_answer")

    def answer(self, qid):
        self.pending_answers.pop(qid, None)
        # t is the `t` of the last line sent, unrounded, so the stream stays in time order.
        line = json.dumps({"t": self.t_now, "event": "overlay_answer", "id": qid, "choice": 0},
                          separators=(",", ":"))
        log(f"[auto] {line}")
        self.send_all(line)

    async def play(self, wait_for_client):
        loop = asyncio.get_running_loop()
        if wait_for_client:
            log("[play] waiting for first client")
            await self.first_client.wait()
        n = 0
        while True:
            n += 1
            log(f"[play] pass {n}: {len(self.timed)} lines, {self.timed[-1][0]:.2f} s at speed x{self.speed:g}")
            self.playing = True
            self.t_now = 0.0
            self.send_all(self.header)
            start = loop.time()
            for t, line in self.timed:
                delay = start + t / self.speed - loop.time()
                if delay > 0:
                    await asyncio.sleep(delay)
                self.t_now = t
                self.send_all(line)
            log(f"[play] pass {n} finished")
            self.playing = False  # a client joining in the gap gets its header from the next pass
            if not self.loop:
                break
            await asyncio.sleep(1.0)
        if self.exit_on_end:
            await asyncio.sleep(AUTO_ANSWER_DELAY_S + 0.2)  # let pending auto-answers flush
            self.done.set()
        else:
            log("[play] session ended; still accepting commands (Ctrl-C to stop)")


async def amain(a):
    header, timed = load_session(a.file)
    if not timed:
        raise ValueError("session has no pose or event lines")
    # Non-WebSocket TCP probes (port checks) otherwise print a long traceback.
    logging.getLogger("websockets.server").setLevel(logging.CRITICAL)
    rp = Replay(header, timed, a.speed, a.loop, a.auto_answer, a.exit_on_end)
    rp.late_header = not a.no_late_header
    stop = asyncio.Event()
    loop = asyncio.get_running_loop()
    for sig in (signal.SIGINT, signal.SIGTERM):
        try:
            loop.add_signal_handler(sig, stop.set)
        except (NotImplementedError, RuntimeError, ValueError):
            pass  # e.g. Windows: Ctrl-C still arrives as KeyboardInterrupt (handled in main)
    async with serve(rp.handler, a.host, a.port) as server:
        # With --port 0 the OS picks the port (one per address family for "localhost").
        for port in sorted({sock.getsockname()[1] for sock in server.sockets}):
            log(f"[serve] ws://{a.host}:{port} replaying {a.file} "
                f"(auto_answer={a.auto_answer}, loop={a.loop})")
        play = asyncio.create_task(rp.play(wait_for_client=not a.no_wait))
        stopped = asyncio.create_task(stop.wait())
        ended = asyncio.create_task(rp.done.wait())  # set by play() only with --exit-on-end
        try:
            await asyncio.wait({play, stopped, ended}, return_when=asyncio.FIRST_COMPLETED)
            if play.done() and not play.cancelled() and play.exception():
                raise play.exception()
            if not (stopped.done() or ended.done()):
                # playback finished: keep serving commands until Ctrl-C (or --exit-on-end)
                await asyncio.wait({stopped, ended}, return_when=asyncio.FIRST_COMPLETED)
        finally:
            for task in (play, stopped, ended):
                task.cancel()
            for handle in rp.pending_answers.values():
                handle.cancel()
    log("[serve] stopped")


def main():
    ap = argparse.ArgumentParser(description="Replay a telemetry session over WebSocket.")
    ap.add_argument("file")
    ap.add_argument("--speed", type=float, default=1.0)
    ap.add_argument("--loop", action="store_true")
    ap.add_argument("--port", type=int, default=8765)
    ap.add_argument("--host", default="localhost")
    ap.add_argument("--auto-answer", action="store_true")
    ap.add_argument("--no-wait", action="store_true", help="start playback without waiting for a client")
    ap.add_argument("--exit-on-end", action="store_true", help="exit after the last line (ignored with --loop)")
    ap.add_argument("--no-late-header", action="store_true",
                    help="like Unity: a client that joins mid-playback gets no header, only the stream from that point")
    a = ap.parse_args()
    if a.speed <= 0:
        ap.error("--speed must be > 0")
    try:
        asyncio.run(amain(a))
    except KeyboardInterrupt:
        log("[serve] interrupted")
    except (OSError, ValueError) as e:
        print(f"ERROR: {type(e).__name__}: {e}", file=sys.stderr)
        sys.exit(2)


if __name__ == "__main__":
    main()
