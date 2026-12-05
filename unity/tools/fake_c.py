#!/usr/bin/env python3
"""TEST STAND-IN for owner C's service, for demo rehearsal only.

This is not the AI attending: no LLM, no speech, no scoring. It connects to Unity (or a replay)
like C would and reacts to two Contract 4 / Contract 2 triggers with fixed test cards:
- every talk_end event -> one overlay_show caption (id c_fake_<n>, DEFAULT_CAPTION, ttl_s 6);
- step_complete:<quiz_step> -> one quiz card copied from the AGENTS.md Contract 4 example
  (id q_fake_<n>), only in practice mode. Contract 4: no quiz cards in assessed mode.
Mode comes from the session header; with no header, from --mode; else unknown and no quiz cards.
Every outgoing command is checked with overlay_contract.check_command before it is sent.
Prints every overlay_answer, talk_start and talk_end with its t. Never computes or prints
scores or assists (AGENTS.md 2.6: that is C's scorer).

Usage: fake_c.py [--url ws://localhost:8765 | --replay [FILE]] [--quiz-step transfer_out]
                 [--caption-text TEXT] [--mode practice|assessed] [--duration S]

--duration 0 (default) runs until Ctrl-C or the server closes. Exit codes: 0 ok (including a
server close), 1 an outgoing command failed the Contract 4 check, 2 cannot connect or bad usage.
"""
import argparse
import asyncio
import json
import sys
from pathlib import Path

TOOLS = Path(__file__).resolve().parent
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

from websockets.asyncio.client import connect  # noqa: E402
from websockets.exceptions import ConnectionClosed, WebSocketException  # noqa: E402

import overlay_contract as oc  # noqa: E402

BANNER = "# TEST STAND-IN for C: not the AI attending, no LLM, no speech"
DEFAULT_CAPTION = "Test stand-in: talk_end received."
CAPTION_TTL_S = 6
MODES = ("practice", "assessed")

# The Contract 4 example quiz from AGENTS.md, minus cmd and id. No other clinical content.
QUIZ_TEXT = "Which structure is this?"
QUIZ_OPTIONS = ["cystic duct", "common bile duct", "cystic artery"]
QUIZ_ANCHOR = "cystic_duct"
QUIZ_HIGHLIGHT = ["cystic_duct"]
QUIZ_TTL_S = 20


def _fmt_t(o):
    t = o.get("t")
    return f"t={t:.2f}" if isinstance(t, (int, float)) and not isinstance(t, bool) else f"t={t!r}"


async def run(url, *, quiz_step="transfer_out", caption_text=DEFAULT_CAPTION, assume_mode=None,
              duration=0.0, out=print, structure_ids=None):
    """Run the stand-in against url. Returns {mode, talk_ends, captions_sent, quizzes_sent, answers}.

    Raises OSError / WebSocketException when it cannot connect, oc.CommandError when an outgoing
    command fails the Contract 4 check (nothing is sent in that case).
    """
    if out is print:
        def out(s):
            print(s, flush=True)
    ids = structure_ids if structure_ids is not None else oc.default_structure_ids()
    state = {"mode": None, "talk_ends": 0, "captions_sent": 0, "quizzes_sent": 0, "answers": []}
    seen_header = False
    step_event = f"step_complete:{quiz_step}"

    def mode_now():
        if seen_header:
            return state["mode"]
        return assume_mode

    out(BANNER)

    async with connect(url, max_queue=None, close_timeout=3) as ws:
        out(f"# connected to {url}; caption on talk_end, quiz on {step_event} (practice only)")
        if assume_mode:
            out(f"# --mode {assume_mode}: used until a session header arrives")

        async def send(obj):
            oc.check_command(obj, ids)  # raises CommandError: never send outside Contract 4
            text = oc.dumps(obj)
            await ws.send(text)
            out(f"-> {text}")

        async def receiver():
            nonlocal seen_header
            async for msg in ws:
                if not isinstance(msg, str):
                    continue
                try:
                    o = json.loads(msg)
                except (ValueError, RecursionError):
                    continue
                if not isinstance(o, dict):
                    continue
                if "schema_version" in o:
                    seen_header = True
                    m = o.get("mode")
                    state["mode"] = m if m in MODES else None
                    note = "" if m in MODES else " (not practice/assessed: no quiz cards)"
                    out(f"# header: session {o.get('session_id')!r} task {o.get('task_id')!r} "
                        f"mode {m!r}{note}")
                    continue
                ev = o.get("event")
                if not isinstance(ev, str):
                    continue  # pose line
                if ev in oc.REPLY_EVENTS:
                    line = f"<- {ev} {_fmt_t(o)}"
                    if ev == "overlay_answer":
                        state["answers"].append(o)
                        line += f" id={o.get('id')!r} choice={o.get('choice')!r}"
                    out(line)
                    for err in oc.check_reply(o):
                        out(f"!! {err}")
                if ev == "talk_end":
                    state["talk_ends"] += 1
                    n = state["captions_sent"] + 1
                    await send(oc.show(f"c_fake_{n:03d}", "caption", caption_text,
                                       ttl_s=CAPTION_TTL_S))
                    state["captions_sent"] = n
                elif ev == step_event:
                    out(f"<- {ev} {_fmt_t(o)}")
                    mode = mode_now()
                    if mode == "practice":
                        n = state["quizzes_sent"] + 1
                        await send(oc.show(f"q_fake_{n:03d}", "quiz", QUIZ_TEXT,
                                           options=QUIZ_OPTIONS, anchor=QUIZ_ANCHOR,
                                           highlight=QUIZ_HIGHLIGHT, ttl_s=QUIZ_TTL_S))
                        state["quizzes_sent"] = n
                    elif mode == "assessed":
                        out("# no quiz card: assessed mode (Contract 4)")
                    else:
                        out("# no quiz card: mode unknown (no header seen and no --mode given)")

        reason = "server closed"
        try:
            await asyncio.wait_for(receiver(), duration if duration and duration > 0 else None)
        except asyncio.TimeoutError:
            reason = f"{duration:g}s elapsed"
        except ConnectionClosed as e:
            reason = f"connection closed: {e}"
        except oc.CommandError:
            reason = "an outgoing command failed the Contract 4 check (see REFUSED)"
            raise
        except asyncio.CancelledError:
            reason = "interrupted"
            raise
        finally:
            if not seen_header:
                state["mode"] = assume_mode
            out(f"# stopped: {reason}")
            out(f"# summary: mode {state['mode']!r}, talk_end {state['talk_ends']}, "
                f"captions sent {state['captions_sent']}, quizzes sent {state['quizzes_sent']}, "
                f"answers {len(state['answers'])}")
    return state


async def _amain(a, structure_ids):
    kw = dict(quiz_step=a.quiz_step, caption_text=a.caption_text, assume_mode=a.mode,
              duration=a.duration, structure_ids=structure_ids)
    if a.replay is None:
        return await run(a.url, **kw)
    from conformance import kit  # lazy: only --replay needs the kit
    async with kit.replay_in_process(Path(a.replay), speed=a.speed, loop=True,
                                     auto_answer=True) as h:
        print(f"# --replay {a.replay} at {h.url} (speed x{a.speed:g}, auto-answer)", flush=True)
        return await run(h.url, **kw)


def main(argv=None):
    ap = argparse.ArgumentParser(
        description="TEST STAND-IN for owner C's service, for demo rehearsal only: not the AI "
                    "attending, no LLM, no speech, no scores. Sends a caption on every talk_end "
                    "and one Contract 4 example quiz card on step_complete:<quiz step> in "
                    "practice mode.")
    ap.add_argument("--url", default="ws://localhost:8765")
    ap.add_argument("--replay", nargs="?", const=str(TOOLS / "samples" / "s_sample_peg.jsonl"),
                    metavar="FILE", help="serve FILE (default: the sample session) in-process "
                                         "with auto-answer and connect to it instead of --url")
    ap.add_argument("--speed", type=float, default=10.0, help="replay speed with --replay")
    ap.add_argument("--quiz-step", default="transfer_out",
                    help="step name whose step_complete triggers the quiz card (Contract 3)")
    ap.add_argument("--caption-text", default=DEFAULT_CAPTION)
    ap.add_argument("--mode", choices=MODES, help="mode to assume when no session header arrives")
    ap.add_argument("--duration", type=float, default=0.0,
                    help="stop after S seconds (0 = until Ctrl-C or the server closes)")
    ap.add_argument("--manifest", help="Contract 1 manifest: structure ids allowed in commands")
    ap.add_argument("--ids", help="extra structure ids file (validate_session.py format)")
    try:
        a = ap.parse_args(argv)
    except SystemExit as e:
        return 0 if e.code == 0 else 2
    if a.speed <= 0 or a.duration < 0:
        print("ERROR: --speed must be > 0 and --duration >= 0", file=sys.stderr, flush=True)
        return 2
    try:
        structure_ids = oc.load_structure_ids(a.manifest, a.ids)
    except (OSError, ValueError) as e:
        print(f"ERROR: cannot read ids: {e}", file=sys.stderr, flush=True)
        return 2
    try:
        asyncio.run(_amain(a, structure_ids))
    except KeyboardInterrupt:
        print("# stopped: Ctrl-C", flush=True)
    except oc.CommandError as e:
        print(f"REFUSED: {e}", flush=True)
        return 1
    except (OSError, WebSocketException) as e:
        target = "the replay" if a.replay is not None else a.url
        print(f"ERROR: cannot connect to {target}: {e}", file=sys.stderr, flush=True)
        return 2
    except ValueError as e:  # bad --replay file
        print(f"ERROR: {e}", file=sys.stderr, flush=True)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
