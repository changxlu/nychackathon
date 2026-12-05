#!/usr/bin/env python3
"""Step-consistency checker for a recorded chole_cvs session (.jsonl, Contract 2).

B-side test tool, not scoring. It checks that the step_complete, clip_placed, cut and task_end
lines obey the rules the Unity chole_cvs parts follow when they write them. It does not check
line format (use validate_session.py for that), computes no metric and gives no pass line.
Simulated training exercise only. Not for clinical use.

Usage:
    python3 unity/tools/check_chole_steps.py SESSION.jsonl [--task-file FILE] [--ids FILE] [--hold-s 1.0]
    (SESSION may also be a .jsonl.gz file.)

Output: 'path:line: error: msg', 'path:line: warning: msg', 'NOTE: msg', then one summary line
listing each step with its t or 'missing'.
Exit 0: no errors. 1: errors. 2: file unreadable, bad JSON, or the header is not task_id chole_cvs.

Where names come from (data first, built-in lists only as a fallback, with a NOTE):
- Step names: --task-file, else contracts/tasks/chole_cvs.json, else STEPS below.
- Structure IDs: --ids, else contracts/ids.json ('structures'), else STRUCTURES below.

Rules (as built by B's Unity parts; t is the event line's 't'):
- step_complete:<step>: <step> is in the task file's list, at most once, and the line has no
  'tool' key. Steps may come in any order.
- clip_placed:<id> and cut:<id>: <id> is a known structure ID. clip_placed carries tool
  'clip_applier'.
- clip_duct: at least 2 clip_placed:cystic_duct at or before its t. clip_artery: the same on
  cystic_artery. (The 4 mm neighbour gap is not visible in telemetry; only the count is checked.)
- divide_duct: a cut:cystic_duct with tool 'scissors' at the same t (|dt| <= 1e-6, same frame),
  and at least 2 clip_placed:cystic_duct at or before t (one each side of the cut; the sides are
  not visible in telemetry). divide_artery: the same on cystic_artery.
- critical_view: clear_triangle and expose_cystic_plate both written at or before it, and
  critical_view.t >= max(their t) + hold_s - 0.1 (0.1 s frame tolerance).
- Warning: critical_view before retract_gallbladder, or with retract_gallbladder absent.
- Warning: task_end more than 0.5 s after the moment both cut:cystic_duct and
  cut:cystic_artery by scissors exist (the task ends itself one frame later).
- NOTE: no task_end (aborted or live session).
- NOTE, order facts for a human reader: clip_placed or scissors cut before
  step_complete:critical_view or with that step absent; clip or cut on a structure other than
  cystic_duct and cystic_artery; cut:cystic_duct or cut:cystic_artery without its divide step.

Import use:
    from check_chole_steps import check_file, check_lines
    r = check_file("sessions/s_0001.jsonl")
    if r.fatal or r.errors: ...  # errors and warnings: lists of (line_no, message); notes: list of str
    r.step_times                 # {step: t} for each step written
"""
import argparse
import gzip
import json
import math
import sys
import zlib
from pathlib import Path

TOOLS = Path(__file__).resolve().parent
REPO_ROOT = TOOLS.parents[1]
DEFAULT_TASK_FILE = REPO_ROOT / "contracts" / "tasks" / "chole_cvs.json"
DEFAULT_IDS_FILE = REPO_ROOT / "contracts" / "ids.json"

TASK_ID = "chole_cvs"
SCHEMA_VERSION = 1

# Fallbacks, used only when the contracts file is missing. Keep equal to contracts/.
STEPS = ["retract_gallbladder", "clear_triangle", "expose_cystic_plate", "critical_view",
         "clip_duct", "clip_artery", "divide_duct", "divide_artery"]
STRUCTURES = ["liver", "gallbladder", "cystic_duct", "cystic_artery", "common_bile_duct",
              "common_hepatic_duct", "right_hepatic_artery",
              "stomach", "colon", "duodenum", "pancreas", "portal_vein_and_splenic_vein"]

DUCT, ARTERY = "cystic_duct", "cystic_artery"
TUBES = (DUCT, ARTERY)
CLIP_STEP = {DUCT: "clip_duct", ARTERY: "clip_artery"}
DIVIDE_STEP = {DUCT: "divide_duct", ARTERY: "divide_artery"}
RETRACT, CLEAR, PLATE, CVS = "retract_gallbladder", "clear_triangle", "expose_cystic_plate", "critical_view"
RULE_STEPS = [RETRACT, CLEAR, PLATE, CVS] + list(CLIP_STEP.values()) + list(DIVIDE_STEP.values())

CLIP_APPLIER, SCISSORS = "clip_applier", "scissors"
MIN_CLIPS = 2           # clips needed on a tube before clip_<tube> and divide_<tube>
SAME_FRAME_S = 1e-6     # divide_<tube> is written in the same frame as its scissors cut
FRAME_TOL_S = 0.1       # allowed slack on the critical_view hold
END_LAG_WARN_S = 0.5    # task_end should follow the second scissors division within this
EPS = 1e-9


class SessionError(ValueError):
    """The session cannot be checked at all (exit 2)."""

    def __init__(self, line_no, message):
        super().__init__(f"line {line_no}: {message}")
        self.line_no = line_no
        self.message = message


class Result:
    """errors and warnings: lists of (line_no, message), sorted by line. notes: list of str.
    step_times: {step: t} of each step's first line. fatal: (line_no, message) when the session
    could not be checked (bad JSON or not a chole_cvs header), else None."""

    def __init__(self, steps=(), notes=()):
        self.errors = []
        self.warnings = []
        self.notes = list(notes)
        self.step_times = {}
        self.step_lines = {}
        self.steps = list(steps)
        self.mode = None
        self.task_end_t = None
        self.fatal = None

    @property
    def ok(self):
        return self.fatal is None and not self.errors

    def err(self, ln, msg):
        self.errors.append((ln, msg))

    def warn(self, ln, msg):
        self.warnings.append((ln, msg))

    def note(self, msg):
        self.notes.append(msg)

    def summary(self):
        parts = []
        for s in self.steps:
            t = self.step_times.get(s)
            parts.append(f"{s} {fmt_t(t)}" if t is not None else f"{s} missing")
        return "steps: " + (", ".join(parts) or "none")


def fmt_t(t):
    return f"t={t:.3f}"


def is_num(v):
    return isinstance(v, (int, float)) and not isinstance(v, bool) and math.isfinite(v)


def _no_dupes(pairs):
    d = {}
    for k, v in pairs:
        if k in d:
            raise ValueError(f"duplicate key {k!r}")
        d[k] = v
    return d


def _bad_const(c):
    raise ValueError(f"non-finite number {c}")


def parse_line(text):
    return json.loads(text, object_pairs_hook=_no_dupes, parse_constant=_bad_const)


# ---- names from the contracts folder ------------------------------------------------------

def load_steps(path=None):
    """Step names of chole_cvs -> (list, note or None). path None = contracts/tasks/chole_cvs.json,
    falling back to STEPS with a note when that file does not exist. A given path must exist.
    Raises OSError or ValueError when the file cannot be used."""
    default = path is None
    p = Path(DEFAULT_TASK_FILE if default else path)
    if default and not p.is_file():
        return list(STEPS), f"no task file {p}: step names checked against the built-in list {STEPS}"
    with open(p, encoding="utf-8") as f:
        data = json.load(f)
    if not isinstance(data, dict):
        raise ValueError(f"task file {p} must be a JSON object")
    if data.get("task_id") != TASK_ID:
        raise ValueError(f"task file {p}: task_id is {data.get('task_id')!r}, expected {TASK_ID!r}")
    steps = data.get("steps")
    if not isinstance(steps, list) or not steps or not all(isinstance(s, str) and s for s in steps):
        raise ValueError(f"task file {p}: 'steps' must be a non-empty list of step names")
    return list(steps), None


def load_structures(path=None):
    """Structure IDs -> (set, note or None). path None = contracts/ids.json, falling back to
    STRUCTURES with a note when that file does not exist. A given path must exist."""
    default = path is None
    p = Path(DEFAULT_IDS_FILE if default else path)
    if default and not p.is_file():
        return set(STRUCTURES), f"no ids file {p}: structure IDs checked against the built-in list {STRUCTURES}"
    with open(p, encoding="utf-8") as f:
        data = json.load(f)
    items = data.get("structures") if isinstance(data, dict) else None
    if not isinstance(items, list):
        raise ValueError(f"ids file {p}: needs a 'structures' list")
    out = set()
    for item in items:
        if isinstance(item, dict):
            item = item.get("id")
        if not isinstance(item, str) or not item:
            raise ValueError(f"ids file {p}: bad entry {item!r} in 'structures'")
        out.add(item)
    return out, None


# ---- the check ----------------------------------------------------------------------------

def _decode(lines):
    """Lines (str, bytes or dict; no line ends) -> list of (line_no, dict). Raises SessionError."""
    out = []
    for ln, line in enumerate(lines, 1):
        if isinstance(line, dict):
            out.append((ln, line))
            continue
        if isinstance(line, (bytes, bytearray)):
            try:
                line = bytes(line).decode("utf-8")
            except UnicodeDecodeError as e:
                raise SessionError(ln, f"not valid UTF-8: {e}") from None
        if ln == 1 and line.startswith("﻿"):
            line = line[1:]
        line = line.rstrip("\r")
        if not line.strip():
            raise SessionError(ln, "blank line (bad JSON)")
        try:
            o = parse_line(line)
        except (ValueError, RecursionError) as e:
            raise SessionError(ln, f"invalid JSON: {e}") from None
        if not isinstance(o, dict):
            raise SessionError(ln, "line is not a JSON object")
        out.append((ln, o))
    return out


def _check_header(rows):
    if not rows:
        raise SessionError(1, "file is empty (no header)")
    ln, h = rows[0]
    if "schema_version" not in h and ("t" in h or "event" in h or "tool" in h):
        raise SessionError(ln, "first line is not the session header")
    if h.get("task_id") != TASK_ID:
        raise SessionError(ln, f"header task_id is {h.get('task_id')!r}; this checker is for {TASK_ID!r} only")
    return h


def check_lines(lines, steps=None, hold_s=1.0, structures=None):
    """Check a session given as lines (str, bytes or already-parsed dicts, header first).
    steps: list of step names (None = load the task file). structures: iterable of structure IDs
    (None = load contracts/ids.json). hold_s: the critical_view hold in seconds. Returns a Result;
    Result.fatal is set instead of raising when the session cannot be checked."""
    notes = []
    if steps is None:
        steps, n = load_steps()
        if n:
            notes.append(n)
    if structures is None:
        structures, n = load_structures()
        if n:
            notes.append(n)
    steps = list(steps)
    structures = set(structures)
    r = Result(steps, notes)
    for s in RULE_STEPS:
        if s not in steps:
            r.note(f"step {s!r} is not in the step list, so its rule is not checked")

    try:
        rows = _decode(lines)
        header = _check_header(rows)
    except SessionError as e:
        r.fatal = (e.line_no, e.message)
        return r
    r.mode = header.get("mode")

    clips = {}   # structure -> [(ln, t)]
    cuts = {}    # structure -> [(ln, t, tool)]
    task_end = None

    for ln, o in rows[1:]:
        if "event" not in o:
            continue  # pose lines and anything else: not this tool's business
        ev = o.get("event")
        if not isinstance(ev, str):
            r.err(ln, f"event must be a string, got {ev!r}")
            continue
        t = o.get("t")
        if not is_num(t):
            r.err(ln, f"event {ev!r} has no finite numeric 't' (got {t!r}); line skipped")
            continue
        base, _, arg = ev.partition(":")
        tool = o.get("tool")

        if base == "step_complete":
            if arg not in steps:
                r.err(ln, f"unknown step {arg!r} (allowed: {steps})")
                continue
            if "tool" in o:
                r.err(ln, f"step line {ev!r} has a 'tool' key ({tool!r}); step lines carry none")
            if arg in r.step_times:
                r.err(ln, f"step {arg!r} written twice (first at line {r.step_lines[arg]}, "
                          f"{fmt_t(r.step_times[arg])})")
                continue
            r.step_times[arg] = t
            r.step_lines[arg] = ln
        elif base in ("clip_placed", "cut"):
            if arg not in structures:
                r.err(ln, f"unknown structure ID {arg!r} in {ev!r} (allowed: {sorted(structures)})")
                continue
            if base == "clip_placed":
                if tool != CLIP_APPLIER:
                    r.err(ln, f"{ev!r} has tool {tool!r}; clip_placed lines carry tool {CLIP_APPLIER!r}")
                clips.setdefault(arg, []).append((ln, t))
            else:
                cuts.setdefault(arg, []).append((ln, t, tool))
        elif base == "task_end":
            if task_end is None:
                task_end = (ln, t)

    _check_clip_steps(r, clips)
    _check_divide_steps(r, clips, cuts)
    _check_critical_view(r, hold_s)
    _check_task_end(r, cuts, task_end)
    if task_end is not None:
        for step, st in r.step_times.items():
            if st > task_end[1]:
                r.err(r.step_lines[step], f"{step} at {fmt_t(st)} is after task_end at {fmt_t(task_end[1])} "
                                          f"(line {task_end[0]}); Unity cannot write a step after the session ends")
    _order_notes(r, clips, cuts)

    r.errors.sort(key=lambda e: e[0])
    r.warnings.sort(key=lambda w: w[0])
    return r


def _clips_by(clips, sid, t):
    return sum(1 for _, ct in clips.get(sid, ()) if ct <= t + SAME_FRAME_S)


def _check_clip_steps(r, clips):
    for sid, step in CLIP_STEP.items():
        if step not in r.step_times:
            continue
        t, ln = r.step_times[step], r.step_lines[step]
        n = _clips_by(clips, sid, t)
        if n < MIN_CLIPS:
            r.err(ln, f"{step} at {fmt_t(t)} needs at least {MIN_CLIPS} clip_placed:{sid} at or before it, found {n}")


def _check_divide_steps(r, clips, cuts):
    for sid, step in DIVIDE_STEP.items():
        if step not in r.step_times:
            continue
        t, ln = r.step_times[step], r.step_lines[step]
        same = [c for c in cuts.get(sid, ()) if abs(c[1] - t) <= SAME_FRAME_S]
        if not same:
            other = [c for c in cuts.get(sid, ()) if c[2] == SCISSORS]
            hint = (f"; nearest scissors cut:{sid} is at line {min(other, key=lambda c: abs(c[1] - t))[0]}"
                    if other else f"; no scissors cut:{sid} in the session")
            r.err(ln, f"{step} at {fmt_t(t)} has no cut:{sid} at the same t (it is written in the cut's frame){hint}")
        elif (_first_scissors_cut(cuts, sid) is not None and any(c[2] == SCISSORS for c in same)
              and not any(c == _first_scissors_cut(cuts, sid) for c in same)):
            first = _first_scissors_cut(cuts, sid)
            r.err(ln, f"{step} at {fmt_t(t)} follows a later scissors cut:{sid}; Unity judges only the first "
                      f"(line {first[0]}, {fmt_t(first[1])})")
        elif not any(c[2] == SCISSORS for c in same):
            tools = sorted({repr(c[2]) for c in same})
            r.err(ln, f"{step} at {fmt_t(t)}: the cut:{sid} at that t has tool {', '.join(tools)}; "
                      f"divide steps follow a {SCISSORS!r} cut")
        n = _clips_by(clips, sid, t)
        if n < MIN_CLIPS:
            r.err(ln, f"{step} at {fmt_t(t)} needs at least {MIN_CLIPS} clip_placed:{sid} at or before it "
                      f"(one each side of the cut), found {n}")


def _check_critical_view(r, hold_s):
    if CVS not in r.step_times:
        return
    t, ln = r.step_times[CVS], r.step_lines[CVS]
    missing = [s for s in (CLEAR, PLATE) if s not in r.step_times or r.step_times[s] > t + SAME_FRAME_S]
    if missing:
        r.err(ln, f"{CVS} at {fmt_t(t)} needs {' and '.join(missing)} written at or before it")
    else:
        later = max(r.step_times[CLEAR], r.step_times[PLATE])
        if t + EPS < later + hold_s - FRAME_TOL_S:
            r.err(ln, f"{CVS} at {fmt_t(t)} is {t - later:.3f} s after the later of {CLEAR} and {PLATE} "
                      f"({fmt_t(later)}); the proxies hold {hold_s:g} s first (tolerance {FRAME_TOL_S:g} s)")
    if RETRACT not in r.step_times:
        r.warn(ln, f"{CVS} written but {RETRACT} never was")
    elif r.step_times[RETRACT] > t + SAME_FRAME_S:
        r.warn(ln, f"{CVS} at {fmt_t(t)} comes before {RETRACT} ({fmt_t(r.step_times[RETRACT])})")


def _first_scissors_cut(cuts, sid):
    xs = [c for c in cuts.get(sid, ()) if c[2] == SCISSORS]
    return min(xs, key=lambda c: c[1]) if xs else None


def _check_task_end(r, cuts, task_end):
    if task_end is None:
        r.note("no task_end: the session was aborted or is still live")
        return
    ln, t = task_end
    r.task_end_t = t
    firsts = [_first_scissors_cut(cuts, sid) for sid in TUBES]
    if all(firsts):
        both = max(firsts, key=lambda c: c[1])
        lag = t - both[1]
        if lag > END_LAG_WARN_S + EPS:
            r.warn(ln, f"task_end at {fmt_t(t)} is {lag:.3f} s after both tubes were cut by scissors "
                       f"(line {both[0]}, {fmt_t(both[1])}); the task ends itself one frame after the second cut")


def _order_notes(r, clips, cuts):
    t_cvs = r.step_times.get(CVS)
    early_clips = sorted((ln, t, f"clip_placed:{sid}") for sid, xs in clips.items() for ln, t in xs
                         if t_cvs is None or t < t_cvs - SAME_FRAME_S)
    early_cuts = sorted((ln, t, f"cut:{sid}") for sid, xs in cuts.items() for ln, t, tool in xs
                        if tool == SCISSORS and (t_cvs is None or t < t_cvs - SAME_FRAME_S))
    for what, xs in (("clip_placed", early_clips), ("scissors cut", early_cuts)):
        if not xs:
            continue
        where = f"before step_complete:{CVS} ({fmt_t(t_cvs)})" if t_cvs is not None else f"with step_complete:{CVS} absent"
        ln, t, ev = xs[0]
        r.note(f"{len(xs)} {what} line(s) {where}; first {ev} at line {ln}, {fmt_t(t)}")

    for base, table in (("clip_placed", clips), ("cut", cuts)):
        for sid in sorted(table):
            if sid in TUBES:
                continue
            xs = table[sid]
            r.note(f"{base}:{sid} x{len(xs)} (first at line {xs[0][0]}, {fmt_t(xs[0][1])}): "
                   f"not {DUCT} or {ARTERY}")

    for sid in TUBES:
        step = DIVIDE_STEP[sid]
        if step in r.step_times or not cuts.get(sid):
            continue
        ln, t, tool = cuts[sid][0]
        r.note(f"cut:{sid} x{len(cuts[sid])} (first at line {ln}, {fmt_t(t)}, tool {tool!r}) "
               f"with no step_complete:{step}")


def check_file(path, steps=None, hold_s=1.0, structures=None):
    """check_lines on a file (.jsonl, or .jsonl.gz as in unity/tools/samples). Raises OSError
    when the file cannot be read."""
    opener = gzip.open if str(path).endswith(".gz") else open
    with opener(path, "rb") as f:
        raw = f.read()
    lines = raw.split(b"\n")
    if lines and lines[-1] == b"":
        lines.pop()
    return check_lines(lines, steps=steps, hold_s=hold_s, structures=structures)


def main(argv=None):
    ap = argparse.ArgumentParser(description="Check step_complete, clip, cut and task_end consistency in a chole_cvs session.")
    ap.add_argument("file")
    ap.add_argument("--task-file", help=f"Contract 3 task file for chole_cvs (default: {DEFAULT_TASK_FILE})")
    ap.add_argument("--ids", help=f"ids file with a 'structures' list (default: {DEFAULT_IDS_FILE})")
    ap.add_argument("--hold-s", type=float, default=1.0, help="critical_view hold in seconds (default 1.0)")
    a = ap.parse_args(argv)
    if not math.isfinite(a.hold_s) or a.hold_s < 0:
        ap.error("--hold-s must be a finite number >= 0")

    notes = []
    try:
        steps, n = load_steps(a.task_file)
        if n:
            notes.append(n)
        structures, n = load_structures(a.ids)
        if n:
            notes.append(n)
        r = check_file(a.file, steps=steps, hold_s=a.hold_s, structures=structures)
    except (OSError, EOFError, ValueError, zlib.error) as e:  # gzip: BadGzipFile is an OSError
        print(f"ERROR: {type(e).__name__}: {e}", file=sys.stderr)
        return 2
    r.notes[:0] = notes
    if r.fatal is not None:
        print(f"{a.file}:{r.fatal[0]}: error: {r.fatal[1]}", file=sys.stderr)
        return 2

    for ln, msg in r.errors:
        print(f"{a.file}:{ln}: error: {msg}")
    for ln, msg in r.warnings:
        print(f"{a.file}:{ln}: warning: {msg}")
    for msg in r.notes:
        print(f"NOTE: {msg}")
    status = "ERRORS" if r.errors else "OK"
    print(f"{status}: {a.file}: mode {r.mode}, {len(r.errors)} error(s), {len(r.warnings)} warning(s); {r.summary()}")
    return 1 if r.errors else 0


if __name__ == "__main__":
    sys.exit(main())
