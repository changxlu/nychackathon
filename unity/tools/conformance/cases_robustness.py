"""Robustness cases for the two-way socket (AGENTS.md 2.4, Contract 4, section 4 item 18).

B must ignore unknown `cmd` values and bad frames instead of crashing or dropping the client,
several clients may be connected at once, and one client leaving must not hurt the others.
A client that joins mid-session should get the session header first; Unity's TelemetryHub
does not resend it today, so robust_late_joiner_header_first is expected to FAIL against
Unity (and against `run.py --replay --like-unity`). That is a known gap, not a kit bug.

Against Unity only "the connection is still alive" is observable for commands (Contract 4 has
no acknowledgement). Against the in-process replay ctx.server_saw() also proves arrival.
No case assumes the first pose line is at t=0 (AGENTS.md 4.8).

Usage (through the runner):
    python3 unity/tools/conformance/run.py --replay -k robustness
    python3 unity/tools/conformance/run.py --replay --like-unity -k robustness
    python3 unity/tools/conformance/run.py --url ws://localhost:8765 -k robustness
"""
import asyncio
import json

from conformance.kit import CaseSkip, case

GROUP = "robustness"
CAPTION_TEXT = "Retract the fundus up and to the right."  # AGENTS.md Contract 4 example
COLLECT_S = 1.5
LATE_JOIN_TRIES = 3
GRACE_S = 0.25  # Unity handles commands on the main thread: give a crash time to show

MALFORMED = (
    "{not json",
    "",
    "null",
    "[]",
    '{"cmd":42}',
    '{"cmd":"overlay_show"}',
    '{"cmd":"overlay_show","id":"x_2","kind":"banner","text":"x"}',
)


def _is_header(frame):
    """A session header line: a JSON object with schema_version 1 and no t (Contract 2)."""
    if not isinstance(frame, str):
        return False
    try:
        o = json.loads(frame)
    except (ValueError, RecursionError):
        return False
    return isinstance(o, dict) and o.get("schema_version") == 1 and "t" not in o


def _short(frame, n=80):
    s = frame if isinstance(frame, str) else repr(frame)
    return s if len(s) <= n else s[:n] + "..."


async def _caption_accepted(ctx, conn, who=""):
    """Send a valid Contract 4 caption; on replay wait until the server saw it. Returns the id."""
    cid = ctx.new_id("c")
    text = await conn.send_json({"cmd": "overlay_show", "id": cid, "kind": "caption",
                                 "text": CAPTION_TEXT, "ttl_s": 6})
    await ctx.server_saw(lambda f, t=text: f == t)
    await _survived(ctx, conn, f"a valid caption{who}")
    return cid


async def _has_stream(ctx, conn, timeout=3.0):
    try:
        await ctx.need_stream(conn, timeout)
        return True
    except CaseSkip:
        return False


async def _survived(ctx, conn, what):
    await asyncio.sleep(GRACE_S)
    ctx.check(await conn.alive(), f"connection dropped after {what}")


def _wire(ctx):
    return "wire only" if ctx.server is None else "server saw it"


@case("robust_unknown_cmd_ignored", group=GROUP, timeout=10.0)
async def robust_unknown_cmd_ignored(ctx):
    """An unknown cmd is ignored without a disconnect, and a valid caption still works (4.18)."""
    conn = await ctx.connect()
    bad = '{"cmd":"self_destruct","id":"x_1"}'
    mark = len(ctx.server.frames) if ctx.server is not None else 0
    await conn.send_text(bad)
    await ctx.server_saw(lambda f: f == bad, since=mark)
    await _survived(ctx, conn, "an unknown cmd")
    cid = await _caption_accepted(ctx, conn)
    return f"unknown cmd ignored, caption {cid} accepted ({_wire(ctx)})"


@case("robust_malformed_json_survived", group=GROUP, timeout=15.0)
async def robust_malformed_json_survived(ctx):
    """Malformed, empty, non-object and incomplete frames are survived one by one."""
    conn = await ctx.connect()
    for text in MALFORMED:
        await conn.send_text(text)
        await _survived(ctx, conn, f"frame {text!r}")
    cid = await _caption_accepted(ctx, conn)
    return f"{len(MALFORMED)} bad frames survived, caption {cid} accepted ({_wire(ctx)})"


@case("robust_binary_frame_ignored", group=GROUP, timeout=10.0)
async def robust_binary_frame_ignored(ctx):
    """A binary frame is ignored without a disconnect (WsServer delivers text frames only)."""
    conn = await ctx.connect()
    data = b"\x00\x01binary"
    mark = len(ctx.server.frames) if ctx.server is not None else 0
    await conn.send_text(data)
    await ctx.server_saw(lambda f: f == data, since=mark)
    await _survived(ctx, conn, "a binary frame")
    cid = await _caption_accepted(ctx, conn)
    return f"binary frame ignored, caption {cid} accepted ({_wire(ctx)})"


def _contiguous_in(a_frames, b_frames):
    """True when b_frames appears as one contiguous run in a_frames, up to the shorter end."""
    if not b_frames:
        return True
    first = b_frames[0]
    for i, f in enumerate(a_frames):
        if f != first:
            continue
        n = min(len(a_frames) - i, len(b_frames))
        if a_frames[i:i + n] == b_frames[:n]:
            return True
    return False


@case("robust_two_clients", group=GROUP, timeout=15.0)
async def robust_two_clients(ctx):
    """Two clients at once both stay alive, get the same stream, and can both send."""
    a = await ctx.connect()
    b = await ctx.connect()
    ctx.check(await a.alive(), "client A dropped after client B connected")
    ctx.check(await b.alive(), "client B dropped after connecting")
    detail = "no telemetry flowing: stream not compared"
    if await _has_stream(ctx, a):
        await asyncio.sleep(COLLECT_S)
        a_frames, b_frames = list(a.frames), list(b.frames)  # one snapshot, same moment
        ctx.check(b_frames, f"client B received nothing in {COLLECT_S:g} s while A did")
        ok = _contiguous_in(a_frames, b_frames)
        if not ok and _is_header(b_frames[0]):
            ok = _contiguous_in(a_frames, b_frames[1:])
        ctx.check(ok, f"client B's stream is not the same run as A's (A {len(a_frames)} frames, "
                      f"B {len(b_frames)}; B first {_short(b_frames[0])})")
        detail = f"same stream on both (A {len(a_frames)}, B {len(b_frames)} frames)"
    ca = await _caption_accepted(ctx, a, " from A")
    cb = await _caption_accepted(ctx, b, " from B")
    ctx.check(await a.alive() and await b.alive(), "a client dropped after both sent")
    return f"{detail}; captions {ca}, {cb} accepted ({_wire(ctx)})"


async def _abort(conn):
    """Drop the connection without a close handshake when possible."""
    transport = getattr(conn.ws, "transport", None)
    if transport is not None:
        transport.abort()
        return "aborted"
    await conn.close()
    return "closed"


@case("robust_client_drop_isolated", group=GROUP, timeout=15.0)
async def robust_client_drop_isolated(ctx):
    """One client vanishing without a close handshake does not hurt the other client."""
    a = await ctx.connect()
    b = await ctx.connect()
    ctx.check(await a.alive() and await b.alive(), "a client dropped before the test")
    streaming = await _has_stream(ctx, a)
    how = await _abort(b)
    await asyncio.sleep(0.3)
    ctx.check(await a.alive(), f"client A dropped after client B {how} its connection")
    detail = f"B {how}, A alive"
    if streaming:
        mark = a.mark()
        ctx.check(await a.wait_any(3.0, since=mark),
                  f"client A stopped receiving telemetry after client B {how}")
        detail += f", A still receiving ({a.mark() - mark} frames)"
    else:
        detail += ", no telemetry flowing: receive not checked"
    cid = await _caption_accepted(ctx, a, " from A")
    return f"{detail}; caption {cid} accepted ({_wire(ctx)})"


@case("robust_late_joiner_header_first", group=GROUP, timeout=15.0)
async def robust_late_joiner_header_first(ctx):
    """A client joining mid-session gets the session header as its first frame."""
    a = await ctx.connect()
    await ctx.need_stream(a)
    for attempt in range(1, LATE_JOIN_TRIES + 1):
        # Join only after A has seen a non-header line, so a session is truly under way.
        while _is_header(a.frames[-1]):
            ctx.check(await a.wait_any(3.0, since=a.mark()), "telemetry stopped after the header")
        a_mark = a.mark()
        b = await ctx.connect()
        ctx.check(await b.wait_any(3.0), "late joiner received nothing in 3 s while a session runs")
        first = b.frames[0]
        if not _is_header(first):
            ctx.fail("late joiner got no header first (Unity TelemetryHub does not resend it; "
                     f"known gap); first frame {_short(first)}")
        # A header that A also received after B joined means a new session started (or a new
        # replay pass): B got the broadcast header, not a late-joiner resend. Try again.
        await asyncio.sleep(0.2)  # let A's copy of a broadcast header arrive
        if any(_is_header(f) for f in a.frames[a_mark:]):
            await b.close()
            continue
        return f"late joiner got the header first (attempt {attempt})"
    ctx.skip(f"a new session started each of {LATE_JOIN_TRIES} tries: could not test a mid-session join")
