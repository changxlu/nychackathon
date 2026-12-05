#!/usr/bin/env python3
"""Send Contract 4 overlay commands to Unity (or a replay) and print what comes back.

Usage:
  overlay_cli.py show --kind quiz --text TEXT --option A --option B [--anchor ID|null]
                      [--highlight ID ...] [--ttl S] [--pause] [--id ID]   [common options]
  overlay_cli.py clear ID                                                  [common options]
  overlay_cli.py example quiz|caption|clear       (the AGENTS.md Contract 4 examples)
  overlay_cli.py scenario FILE                    (send / send_raw / wait_s / expect steps)
  overlay_cli.py send TEXT                        (raw text frame, never validated)
  overlay_cli.py watch                            (only print what arrives)

Common options (after the subcommand):
  --url URL        default ws://localhost:8765 (Unity in Play mode, a task running)
  --replay [FILE]  serve a recorded session in-process instead (default: samples/s_sample_peg.jsonl,
                   auto-answers quiz cards with choice 0, speed 10, loop)
  --listen S       seconds to keep printing after the last send (default 3; watch: until Ctrl-C)
  --all            also print pose lines
  --raw            send commands that break Contract 4 anyway (with a warning)
  --dry-run        validate and print, no socket
  --manifest FILE / --ids FILE   structure ids allowed in anchor and highlight
  --json           stdout carries only the received lines; notes go to stderr

Output: "-> " sent, "<- " received, "# " note, "REFUSED: " validator error,
"!! " a reply (overlay_answer, talk_start, talk_end) that breaks Contract 4.
Exit: 0 ok, 1 refused command / unmet expect / bad reply, 2 cannot connect or bad usage or file.
Contract 4 has no acknowledgement: Unity sends nothing back for overlay_show or overlay_clear.
"""
import argparse
import asyncio
import json
import sys
from pathlib import Path

TOOLS = Path(__file__).resolve().parent
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

import overlay_contract as oc  # noqa: E402

DEFAULT_URL = "ws://localhost:8765"
SAMPLE = TOOLS / "samples" / "s_sample_peg.jsonl"
DEFAULT_LISTEN_S = 3.0

# The three C-to-B objects of AGENTS.md Contract 4, key order as written there.
EXAMPLES = {
    "quiz": oc.show("q_014", "quiz", "Which structure is this?",
                    options=["cystic duct", "common bile duct", "cystic artery"],
                    anchor="cystic_duct", highlight=["cystic_duct"], ttl_s=20),
    "caption": oc.show("c_015", "caption", "Retract the fundus up and to the right.", ttl_s=6),
    "clear": oc.clear("q_014"),
}


class Out:
    """Routes output: received lines always to stdout; everything else to stderr with --json."""

    def __init__(self, as_json):
        self.as_json = as_json

    def note(self, msg):
        print(msg, file=sys.stderr if self.as_json else sys.stdout, flush=True)

    def received(self, text, shown):
        if self.as_json:
            print(text, flush=True)
        else:
            print(shown, flush=True)


def _num(s):
    try:
        return int(s)
    except ValueError:
        return float(s)


def build_steps(a, out):
    """-> list of step dicts in scenario format, or raises ValueError (exit 2)."""
    if a.sub == "show":
        anchor = oc.MISSING
        if a.anchor is not None:
            anchor = None if a.anchor == "null" else a.anchor
        oid = a.id or f"{(a.kind or 'x')[:1]}_001"
        obj = oc.show(oid, a.kind, a.text, options=a.option or None, anchor=anchor,
                      highlight=a.highlight, ttl_s=a.ttl, pause=True if a.pause else None)
        return [{"send": obj}]
    if a.sub == "clear":
        return [{"send": oc.clear(a.target_id)}]
    if a.sub == "example":
        return [{"send": dict(EXAMPLES[a.which])}]
    if a.sub == "send":
        return [{"send_raw": a.text}]
    if a.sub == "scenario":
        sc = oc.load_scenario(a.file)
        out.note(f"# scenario {sc['name']}: {sc['description']}")
        return list(sc["steps"])
    return []  # watch


def check_steps(steps, a, out, structure_ids):
    """Validate every send step. Returns False if anything is refused (and --raw is off)."""
    ok = True
    for i, st in enumerate(steps, 1):
        if "send" not in st:
            continue
        errors, warnings = oc.validate_command(st["send"], structure_ids)
        where = f"step {i}: " if len(steps) > 1 else ""
        for w in warnings:
            out.note(f"# warning: {where}{w}")
        if errors:
            if a.raw:
                out.note(f"# warning: --raw: {where}sending a command that breaks Contract 4: "
                         + "; ".join(errors))
            else:
                for e in errors:
                    out.note(f"REFUSED: {where}{e}")
                ok = False
    return ok


def matches(expect, obj):
    return isinstance(obj, dict) and all(k in obj and obj[k] == v for k, v in expect.items())


def step_text(st):
    if "send" in st:
        return oc.dumps(st["send"])
    return st.get("send_raw")


class Session:
    def __init__(self, a, out):
        self.a, self.out = a, out
        self.objs = []          # received JSON objects, in order
        self.cursor = 0         # expect steps search from here
        self.new = asyncio.Event()
        self.bad_replies = 0
        self.closed = None      # close reason once the server is gone

    def on_frame(self, msg):
        if isinstance(msg, bytes):
            self.out.note(f"<- (binary frame, {len(msg)} bytes)")
            return
        kind = oc.classify_line(msg)
        obj = None
        try:
            obj = json.loads(msg)
        except (ValueError, RecursionError):
            pass
        if isinstance(obj, dict):
            self.objs.append(obj)
            self.new.set()
        if kind == "pose" and not self.a.all:
            return
        shown = f"<- {msg}"
        if kind == "event" and isinstance(obj, dict):
            t = obj.get("t")
            tt = f"{t:.3f}" if oc._is_num(t) else repr(t)
            shown = f"<- t={tt} {obj.get('event')}: {msg}"
        self.out.received(msg, shown)
        for err in oc.check_reply(obj):
            self.bad_replies += 1
            self.out.note(f"!! {err}")

    async def reader(self, ws):
        from websockets.exceptions import ConnectionClosed
        try:
            async for msg in ws:
                self.on_frame(msg)
        except ConnectionClosed as e:
            self.closed = str(e)
        else:
            self.closed = "server closed the connection"
        self.out.note(f"# connection closed: {self.closed}")
        self.new.set()

    async def expect(self, want, timeout):
        loop = asyncio.get_running_loop()
        deadline = loop.time() + timeout
        while True:
            for i in range(self.cursor, len(self.objs)):
                if matches(want, self.objs[i]):
                    self.cursor = i + 1
                    return True
            self.cursor = len(self.objs)
            left = deadline - loop.time()
            if left <= 0 or self.closed is not None:
                return False
            self.new.clear()
            try:
                await asyncio.wait_for(self.new.wait(), left)
            except asyncio.TimeoutError:
                pass

    async def run(self, url, steps):
        """-> exit code."""
        from websockets.asyncio.client import connect
        a, out = self.a, self.out
        try:
            ws = await connect(url, max_queue=None, close_timeout=3)
        except Exception as e:  # OSError, InvalidURI, InvalidHandshake, timeouts
            out.note(f"cannot connect to {url}: is Unity in Play mode? Or use --replay ({type(e).__name__}: {e})")
            return 2
        out.note(f"# connected to {url}")
        reader = asyncio.create_task(self.reader(ws))
        code = 0
        try:
            for st in steps:
                if "note" in st:
                    out.note(f"# note: {st['note']}")
                if "send" in st or "send_raw" in st:
                    text = step_text(st)
                    if self.closed is not None:
                        out.note(f"# not sent, connection is closed: {text}")
                        return 2
                    try:
                        await ws.send(text)
                    except Exception as e:
                        out.note(f"# send failed ({type(e).__name__}: {e}): {text}")
                        return 2
                    out.note(f"-> {text}")
                elif "wait_s" in st:
                    out.note(f"# wait {st['wait_s']} s")
                    await asyncio.sleep(st["wait_s"])
                elif "expect" in st:
                    timeout = st.get("timeout_s", oc.DEFAULT_EXPECT_TIMEOUT_S)
                    out.note(f"# expect {oc.dumps(st['expect'])} within {timeout} s")
                    if await self.expect(st["expect"], timeout):
                        out.note("# expect met")
                    else:
                        out.note(f"# expect NOT met after {timeout} s: {oc.dumps(st['expect'])}")
                        return 1
            listen = a.listen
            if listen is None:
                listen = None if a.sub == "watch" else DEFAULT_LISTEN_S
            if listen is None:
                out.note("# watching; Ctrl-C to stop")
                await reader
            elif listen > 0:
                try:
                    await asyncio.wait_for(asyncio.shield(reader), listen)
                except asyncio.TimeoutError:
                    pass
            if self.bad_replies:
                code = 1
            return code
        finally:
            reader.cancel()
            try:
                await ws.close()
            except Exception:
                pass


async def amain(a, steps, out):
    session = Session(a, out)
    if a.replay is None:
        return await session.run(a.url, steps)
    try:
        from conformance.kit import replay_in_process  # lazy: only --replay needs the kit
    except ImportError as e:
        out.note(f"--replay needs tools/conformance/kit.py ({e}); run replay_server.py in "
                 "another terminal and pass --url instead")
        return 2
    session_file = a.replay or str(SAMPLE)
    try:
        async with replay_in_process(session_file, speed=10.0, loop=True, auto_answer=True) as h:
            out.note(f"# replay of {session_file} at {h.url} (auto-answer on, speed 10, loop)")
            return await session.run(h.url, steps)
    except (OSError, ValueError) as e:
        out.note(f"cannot start replay of {session_file}: {type(e).__name__}: {e}")
        return 2


def parser():
    common = argparse.ArgumentParser(add_help=False)
    common.add_argument("--url", default=DEFAULT_URL, help=f"WebSocket URL (default {DEFAULT_URL})")
    common.add_argument("--replay", nargs="?", const="", default=None, metavar="FILE",
                        help="serve a recorded session in-process (default: the sample session)")
    common.add_argument("--listen", type=float, default=None, metavar="S",
                        help="seconds to print after the last send (default 3; watch: until Ctrl-C)")
    common.add_argument("--all", action="store_true", help="also print pose lines")
    common.add_argument("--raw", action="store_true", help="send commands that break Contract 4 anyway")
    common.add_argument("--dry-run", action="store_true", help="validate and print, no socket")
    common.add_argument("--manifest", metavar="FILE", help="Contract 1 manifest: its structure ids")
    common.add_argument("--ids", metavar="FILE", help="extra structure ids (JSON list or ids.json)")
    common.add_argument("--json", action="store_true", help="stdout = received lines only")

    ap = argparse.ArgumentParser(description="Send Contract 4 overlay commands and print the replies.")
    sub = ap.add_subparsers(dest="sub", required=True, metavar="COMMAND")

    p = sub.add_parser("show", parents=[common], help="send one overlay_show")
    p.add_argument("--kind", required=True, help="quiz, hint, label or caption")
    p.add_argument("--text")
    p.add_argument("--option", action="append", metavar="TEXT", help="quiz option (repeatable)")
    p.add_argument("--anchor", metavar="ID|null", help="structure id to pin the card near, or null")
    p.add_argument("--highlight", action="append", metavar="ID", help="structure id to outline (repeatable)")
    p.add_argument("--ttl", type=_num, metavar="S", help="ttl_s, seconds (0 or none: stays until cleared)")
    p.add_argument("--pause", action="store_true", help='add "pause":true (physics paused while shown)')
    p.add_argument("--id", help="card id (default: first letter of kind + _001)")

    p = sub.add_parser("clear", parents=[common], help="send one overlay_clear")
    p.add_argument("target_id", metavar="ID")

    p = sub.add_parser("example", parents=[common], help="send a Contract 4 example")
    p.add_argument("which", choices=sorted(EXAMPLES))

    p = sub.add_parser("scenario", parents=[common], help="run a scenario file")
    p.add_argument("file")

    p = sub.add_parser("send", parents=[common], help="send TEXT verbatim (never validated)")
    p.add_argument("text")

    sub.add_parser("watch", parents=[common], help="only print what arrives")
    return ap


def main(argv=None):
    a = parser().parse_args(argv)
    out = Out(a.json)
    try:
        structure_ids = oc.load_structure_ids(a.manifest, a.ids)
    except (OSError, ValueError) as e:
        out.note(f"ERROR: cannot load structure ids: {e}")
        return 2
    try:
        steps = build_steps(a, out)
    except ValueError as e:
        out.note(f"ERROR: {e}")
        return 2
    if not check_steps(steps, a, out, structure_ids):
        return 1

    if a.dry_run:
        for st in steps:
            if "note" in st:
                out.note(f"# note: {st['note']}")
            if "send" in st or "send_raw" in st:
                out.note(f"-> {step_text(st)}")
            elif "wait_s" in st:
                out.note(f"# wait {st['wait_s']} s")
            elif "expect" in st:
                out.note(f"# expect {oc.dumps(st['expect'])} within "
                         f"{st.get('timeout_s', oc.DEFAULT_EXPECT_TIMEOUT_S)} s")
        out.note("# dry run: nothing sent")
        return 0

    try:
        return asyncio.run(amain(a, steps, out))
    except KeyboardInterrupt:
        return 0


if __name__ == "__main__":
    sys.exit(main())
