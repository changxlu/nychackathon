"""Event cases: what B sends to C (AGENTS.md Contract 2, Contract 4 B to C, 2.3, 2.4).

- event_overlay_answer_shape: a quiz card gets an overlay_answer with its id and a zero-based choice.
- event_talk_start_end: talk_start then talk_end arrive as events with t, in order.
- event_stream_contract2: every line received in a capture window validates as Contract 2.
- event_header_shape: the session header has exactly the Contract 2 keys.

On replay the sample session and --auto-answer drive every case. On Unity, TelemetryHub sends
nothing until a task starts and drops talk and overlay_answer events when no task runs, so these
cases skip without telemetry, and the answer and talk cases need a person (--interactive).
No case assumes the first pose line is at t=0 (AGENTS.md 4.8) or requires force (4.10).

Usage (through the runner):
    python3 unity/tools/conformance/run.py --replay -k events
    python3 unity/tools/conformance/run.py --url ws://localhost:8765 -k events --interactive
"""
import asyncio
import json
import math
import sys

from conformance import kit
from conformance.kit import case

import overlay_contract
import validate_session

GROUP = "events"
QUIZ_SCENARIO, QUIZ_ID = "quiz_answer", "q_401"
ANSWER_WAIT_REPLAY_S = 5.0     # replay auto-answers 0.5 s after the show
ANSWER_WAIT_PERSON_S = 40.0    # capped below by the card ttl_s: an expired card cannot be answered
TALK_WAIT_REPLAY_S = 15.0      # one sample pass is about 6 s at speed 10, plus a 1 s gap
TALK_WAIT_PERSON_S = 40.0
# Contract 2, first line of every session.
HEADER_KEYS = {"schema_version", "session_id", "user_id", "task_id", "case_id", "mode"}
MODES = ("practice", "assessed")
MAX_SHOWN_ERRORS = 3


def _parse(frame):
    if not isinstance(frame, str):
        return None
    try:
        o = json.loads(frame)
    except (ValueError, RecursionError):
        return None
    return o if isinstance(o, dict) else None


def _is_header(o):
    return isinstance(o, dict) and "schema_version" in o


def _num(v):
    return isinstance(v, (int, float)) and not isinstance(v, bool) and math.isfinite(v)


def _index_of(conn, obj, since=0):
    """Frame index of the first frame at or after `since` whose JSON equals obj."""
    for i in range(since, len(conn.frames)):
        if _parse(conn.frames[i]) == obj:
            return i
    return None


def _action(text):
    print(f"ACTION: {text}", file=sys.stderr, flush=True)


def _replay_pass_s(ctx):
    """Seconds for one replay pass plus its gap, when the in-process replay is known."""
    rp = ctx.server
    if rp is not None and getattr(rp, "timed", None) and getattr(rp, "speed", 0) > 0:
        return rp.timed[-1][0] / rp.speed + 2.0
    return TALK_WAIT_REPLAY_S


def _validator(ctx):
    return validate_session.make_validator(ids=set(ctx.structure_ids), allow_incomplete=True)


@case("event_overlay_answer_shape", group=GROUP, timeout=60.0)
async def event_overlay_answer_shape(ctx):
    """A quiz card gets an overlay_answer with its id, a zero-based choice and t (Contract 4)."""
    auto = ctx.target == "replay"
    if not auto and not ctx.interactive:
        ctx.manual("needs a person to answer the card; rerun with --interactive")
    cmd = kit.scenario_command(QUIZ_SCENARIO, QUIZ_ID)
    qid = ctx.new_id("q")
    cmd["id"] = qid
    options = cmd["options"]
    conn = await ctx.connect()
    if not auto:
        await ctx.need_stream(conn)  # Unity drops overlay_answer when no task runs
    mark = conn.mark()
    text = await conn.send_json(cmd)
    await ctx.server_saw(lambda f, t=text: f == t)
    want = 0 if auto else 1
    if not auto:
        _action(f"answer the second option on card {qid} (click it or press 2)")
    ans = await conn.wait_for(
        lambda o: o.get("event") == "overlay_answer" and o.get("id") == qid,
        ANSWER_WAIT_REPLAY_S if auto else min(ANSWER_WAIT_PERSON_S, float(cmd.get("ttl_s") or ANSWER_WAIT_PERSON_S) + 1.0),
        since=mark,
        what=f"overlay_answer for {qid}")
    errors = overlay_contract.check_reply(ans)
    ctx.check(not errors, "; ".join(errors))
    choice = ans["choice"]
    ctx.check(0 <= choice < len(options),
              f"choice {choice} is outside the {len(options)} options (zero-based)")
    ctx.check(choice == want, f"expected choice {want} "
              f"({'replay auto-answer' if auto else 'second option'}), got {choice}")
    # t must not go back in the stream it joins (Contract 2: t is seconds since task_start).
    idx = _index_of(conn, ans, mark)
    prev_t = None
    for f in reversed(conn.frames[:idx] if idx is not None else []):
        o = _parse(f)
        if _is_header(o):
            break
        if o is not None and _num(o.get("t")):
            prev_t = o["t"]
            break
    if prev_t is not None:
        ctx.check(ans["t"] >= prev_t, f"overlay_answer t={ans['t']} is before the previous line t={prev_t}")
    await conn.send_json(overlay_contract.clear(qid))
    who = "replay auto-answer" if auto else "answered by a person"
    return f"{qid} choice {choice} at t={ans['t']:g} ({who})"


@case("event_talk_start_end", group=GROUP, timeout=60.0)
async def event_talk_start_end(ctx):
    """talk_start then talk_end arrive as events with t, paired and in time order (Contract 4)."""
    auto = ctx.target == "replay"
    if not auto and not ctx.interactive:
        ctx.manual("needs a person to hold T; rerun with --interactive")
    conn = await ctx.connect()
    if not auto:
        await ctx.need_stream(conn)  # Unity drops talk events when no task runs
        _action("hold T for 2 s, then release it")
    wait = max(TALK_WAIT_REPLAY_S, _replay_pass_s(ctx)) if auto else TALK_WAIT_PERSON_S
    start = await conn.wait_for(lambda o: o.get("event") == "talk_start", wait, what="talk_start")
    errors = overlay_contract.check_reply(start)
    ctx.check(not errors, "; ".join(errors))
    i = _index_of(conn, start)
    after = (i + 1) if i is not None else conn.mark()
    nxt = await conn.wait_for(lambda o: o.get("event") in ("talk_start", "talk_end") or _is_header(o),
                              wait, since=after, what="talk_end after talk_start")
    ctx.check(not _is_header(nxt), "a new session header came before talk_end (talk_start never closed)")
    ctx.check(nxt.get("event") == "talk_end", "a second talk_start came before talk_end")
    errors = overlay_contract.check_reply(nxt)
    ctx.check(not errors, "; ".join(errors))
    ctx.check(nxt["t"] >= start["t"], f"talk_end t={nxt['t']} is before talk_start t={start['t']}")
    return f"talk_start t={start['t']:g}, talk_end t={nxt['t']:g}"


class _LineChecker:
    """Per-line Contract 2 checks for lines that cannot be validated as a whole session
    (joined mid-session, so no task_start in the capture). Collects (frame_no, msg)."""

    def __init__(self, ctx, task_id, errors, notes):
        self.v = _validator(ctx)
        self.task_id = task_id
        self.errors = errors
        self.notes = notes
        self.last_t = None
        self.end_frame = None

    def header(self, frame_no, o):
        self.v.errors.clear()
        self.task_id = self.v.check_header(frame_no, o)
        self._take()

    def line(self, frame_no, o):
        t = o.get("t")
        if "t" not in o:
            self.errors.append((frame_no, "missing 't'"))
        elif not _num(t):
            self.errors.append((frame_no, f"'t' must be a finite number, got {t!r}"))
        elif t < 0:
            self.errors.append((frame_no, f"'t' is negative ({t}); t is seconds since task_start"))
        else:
            if self.last_t is not None and t < self.last_t:
                self.errors.append((frame_no, f"'t' decreased: {t} after {self.last_t}"))
            self.last_t = t if self.last_t is None else max(self.last_t, t)
        if self.end_frame is not None:
            self.errors.append((frame_no, f"line after task_end (frame {self.end_frame})"))
        if "event" in o:
            if "pos" in o or "rot" in o:
                self.errors.append((frame_no, "line has both 'event' and pose fields"))
            base = self.v.check_event(frame_no, o, self.task_id)
            if base == "task_end" and self.end_frame is None:
                self.end_frame = frame_no
        elif "tool" in o or "pos" in o:
            self.v.check_pose(frame_no, o)
        else:
            self.errors.append((frame_no, "line is neither a pose line (tool/pos) nor an event line (event)"))
        self._take()

    def _take(self):
        for ln, msg in self.v.errors:
            if self.task_id is None and msg.startswith("cannot check step"):
                self.notes.add("no header seen: task unknown, step names not checked")
                continue
            self.errors.append((ln, msg))
        self.v.errors.clear()


@case("event_stream_contract2", group=GROUP, timeout=120.0)
async def event_stream_contract2(ctx):
    """Every line B sends in the capture window validates as Contract 2 (header, pose, event)."""
    conn = await ctx.connect()
    await ctx.need_stream(conn)
    await asyncio.sleep(ctx.duration)
    frames = list(conn.frames)
    errors, notes = [], set()
    objs = []
    for n, f in enumerate(frames, 1):
        if not isinstance(f, str):
            errors.append((n, f"binary frame ({len(f)} bytes): Contract 2 lines are UTF-8 JSON text"))
            objs.append(None)
            continue
        try:
            o = json.loads(f)
        except (ValueError, RecursionError) as e:
            errors.append((n, f"invalid JSON: {e}"))
            objs.append(None)
            continue
        if not isinstance(o, dict):
            errors.append((n, "line is not a JSON object"))
            o = None
        objs.append(o)

    # Split at headers: each header starts a pass (a session, or a replay loop).
    starts = [i for i, o in enumerate(objs) if _is_header(o)]
    bounds = []
    if not starts or starts[0] > 0:
        bounds.append((0, starts[0] if starts else len(objs), False))
    for k, s in enumerate(starts):
        bounds.append((s, starts[k + 1] if k + 1 < len(starts) else len(objs), True))

    whole = partial = loose = 0
    for lo, hi, has_header in bounds:
        seg = [(i, objs[i]) for i in range(lo, hi) if objs[i] is not None]
        if not seg:
            continue
        body = [o for _, o in seg[1:]] if has_header else [o for _, o in seg]
        first_event = next((o.get("event") for o in body if "event" in o), None)
        if has_header and first_event == "task_start":
            # A full pass from its header: validate as a (possibly unfinished) session.
            v = validate_session.validate_lines([frames[i] for i, _ in seg],
                                                ids=set(ctx.structure_ids), allow_incomplete=True)
            errors.extend((seg[ln - 1][0] + 1 if 0 < ln <= len(seg) else seg[-1][0] + 1, msg)
                          for ln, msg in v.errors)
            whole += 1
            continue
        checker = _LineChecker(ctx, None, errors, notes)
        rest = seg
        if has_header:
            checker.header(seg[0][0] + 1, seg[0][1])
            rest = seg[1:]
            partial += 1
        else:
            loose += len(rest)
        for i, o in rest:
            checker.line(i + 1, o)

    errors.sort(key=lambda e: e[0])
    if errors:
        shown = "; ".join(f"frame {ln}: {msg}" for ln, msg in errors[:MAX_SHOWN_ERRORS])
        ctx.fail(f"{len(errors)} Contract 2 error(s) in {len(frames)} frames: {shown}")
    parts = [f"{len(frames)} frames in {ctx.duration:g} s"]
    if whole:
        parts.append(f"{whole} pass(es) validated from task_start")
    if partial:
        parts.append(f"{partial} mid-session header segment(s) checked line by line")
    if loose:
        parts.append(f"{loose} line(s) before any header checked line by line")
    parts.extend(sorted(notes))
    return "; ".join(parts)


@case("event_header_shape", group=GROUP, timeout=60.0)
async def event_header_shape(ctx):
    """The session header has exactly the Contract 2 keys, schema_version 1 and a valid mode."""
    conn = await ctx.connect()
    on_replay = ctx.target == "replay"
    wait = max(ctx.duration, _replay_pass_s(ctx)) if on_replay else max(ctx.duration, 1.0)
    try:
        h = await conn.wait_for(_is_header, wait, what="session header")
    except kit.CaseFail:
        if conn.closed or on_replay:
            raise
        ctx.skip("no header within the capture: connect before the task starts to see the header")
    keys = set(h)
    missing, extra = sorted(HEADER_KEYS - keys), sorted(keys - HEADER_KEYS)
    ctx.check(not missing, f"header missing keys: {', '.join(missing)}")
    ctx.check(not extra, f"header has keys outside Contract 2: {', '.join(extra)}")
    sv = h["schema_version"]
    ctx.check(isinstance(sv, int) and not isinstance(sv, bool) and sv == 1,
              f"schema_version must be integer 1, got {sv!r}")
    ctx.check(h["mode"] in MODES, f"mode must be practice or assessed, got {h['mode']!r}")
    v = _validator(ctx)
    v.check_header(1, h)
    ctx.check(not v.errors, "; ".join(msg for _, msg in v.errors[:MAX_SHOWN_ERRORS]))
    return f"{h['session_id']} {h['task_id']} {h['case_id']} {h['mode']}"
