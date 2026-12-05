#!/usr/bin/env python3
"""Tiny test client for the telemetry WebSocket (ws://localhost:8765).

Usage: ws_client.py [--url ws://localhost:8765] [--duration S] [--max-lines N] [--events-only]
                    [--send-quiz] [--send-caption] [--send-clear ID] [--send-unknown]
                    [--send TEXT] [--send-after S] [-i] [--out FILE]

Prints every received line (or only non-pose lines with --events-only), then a summary.
The --send-* options send Contract 4 test commands --send-after seconds after connecting;
--send '<json>' (same as --send-raw, repeatable) sends any text frame.
-i / --interactive: every line typed on stdin is sent as one text frame (hand-typed commands).
--out FILE: also write the received lines, and nothing else, to FILE (a .jsonl capture that
validate_session.py can check).
"""
import argparse
import asyncio
import json
import sys
import threading

from websockets.asyncio.client import connect
from websockets.exceptions import ConnectionClosed, WebSocketException

QUIZ = {"cmd": "overlay_show", "id": "q_014", "kind": "quiz", "text": "Which structure is this?",
        "options": ["cystic duct", "common bile duct", "cystic artery"],
        "anchor": "cystic_duct", "highlight": ["cystic_duct"], "ttl_s": 20}
CAPTION = {"cmd": "overlay_show", "id": "c_015", "kind": "caption",
           "text": "Retract the fundus up and to the right.", "ttl_s": 6}
UNKNOWN = {"cmd": "self_destruct", "id": "x_1"}


async def run(a):
    outgoing = []
    if a.send_quiz:
        outgoing.append(json.dumps(QUIZ))
    if a.send_caption:
        outgoing.append(json.dumps(CAPTION))
    if a.send_clear:
        outgoing.append(json.dumps({"cmd": "overlay_clear", "id": a.send_clear}))
    if a.send_unknown:
        outgoing.append(json.dumps(UNKNOWN))
    outgoing += a.send_raw

    counts = {"header": 0, "pose": 0, "event": 0, "other": 0}
    out = open(a.out, "w", encoding="utf-8", newline="\n") if a.out else None

    # max_queue=None: never pause reading. With the default queue of 16 frames a client that stops
    # early (--max-lines, --duration) never sees the server's close frame behind the unread
    # telemetry and hangs for the 10 s close timeout.
    async with connect(a.url, max_queue=None, close_timeout=3) as ws:
        print(f"# connected to {a.url}", flush=True)

        async def sender():
            await asyncio.sleep(a.send_after)
            for m in outgoing:
                await ws.send(m)
                print(f"# sent {m}", flush=True)

        send_task = asyncio.create_task(sender())

        async def typed():
            # stdin is read on a daemon thread so Ctrl-C and --duration still end the client.
            loop = asyncio.get_running_loop()
            queue = asyncio.Queue()

            def reader():
                try:
                    for line in sys.stdin:
                        loop.call_soon_threadsafe(queue.put_nowait, line)
                except (RuntimeError, ValueError, OSError):
                    pass  # loop or stdin closed

            threading.Thread(target=reader, name="stdin", daemon=True).start()
            print("# interactive: type a JSON command and press Enter to send it", flush=True)
            while True:
                m = (await queue.get()).strip()
                if not m:
                    continue
                try:
                    json.loads(m)
                except ValueError:
                    print("# warning: not valid JSON, sending it anyway", flush=True)
                try:
                    await ws.send(m)
                except ConnectionClosed:
                    return
                print(f"# sent {m}", flush=True)

        typed_task = asyncio.create_task(typed()) if a.interactive else None

        async def receiver():
            n = 0
            async for msg in ws:
                n += 1
                kind = "other"
                try:
                    o = json.loads(msg)
                    if isinstance(o, dict):
                        kind = ("header" if "schema_version" in o else
                                "event" if "event" in o else
                                "pose" if "pos" in o else "other")
                except ValueError:
                    pass
                counts[kind] += 1
                if out is not None and isinstance(msg, str):
                    out.write(msg + "\n")
                    out.flush()
                if not (a.events_only and kind == "pose"):
                    print(msg, flush=True)
                if a.max_lines and n >= a.max_lines:
                    return

        try:
            await asyncio.wait_for(receiver(), a.duration if a.duration > 0 else None)
            print("# stopped: max lines reached or server closed", flush=True)
        except asyncio.TimeoutError:
            print(f"# stopped: {a.duration}s elapsed", flush=True)
        except ConnectionClosed as e:
            print(f"# connection closed: {e}", flush=True)
        send_task.cancel()
        if typed_task is not None:
            typed_task.cancel()
    if out is not None:
        out.close()
    print(f"# received: {counts}", flush=True)


def main(argv=None):
    ap = argparse.ArgumentParser(description="Telemetry WebSocket test client.")
    ap.add_argument("--url", default="ws://localhost:8765")
    ap.add_argument("--duration", type=float, default=0, help="stop after S seconds (0 = until server closes)")
    ap.add_argument("--max-lines", type=int, default=0, help="stop after N received lines (0 = no limit)")
    ap.add_argument("--events-only", action="store_true", help="do not print pose lines")
    ap.add_argument("--send-quiz", action="store_true", help="send a quiz overlay_show (id q_014)")
    ap.add_argument("--send-caption", action="store_true", help="send a caption overlay_show (id c_015)")
    ap.add_argument("--send-clear", metavar="ID", help="send overlay_clear for ID")
    ap.add_argument("--send-unknown", action="store_true", help="send an unknown cmd (server must ignore it)")
    ap.add_argument("--send-raw", "--send", dest="send_raw", action="append", default=[], metavar="TEXT",
                    help="send TEXT verbatim, e.g. a JSON command (repeatable)")
    ap.add_argument("--send-after", type=float, default=0.5, help="seconds to wait before sending")
    ap.add_argument("-i", "--interactive", action="store_true",
                    help="send every line typed on stdin as one text frame")
    ap.add_argument("--out", metavar="FILE", help="also write every received line to FILE (.jsonl capture)")
    a = ap.parse_args(argv)
    try:
        asyncio.run(run(a))
    except KeyboardInterrupt:
        pass
    except (OSError, WebSocketException) as e:
        print(f"ERROR: cannot connect to {a.url}: {e}", file=sys.stderr)
        sys.exit(2)


if __name__ == "__main__":
    main()
