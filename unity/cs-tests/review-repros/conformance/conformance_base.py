"""Helpers shared by the mutations_*.py modules of the conformance matrix.

Standard library only. Nothing here opens a network port or writes a file.

Line numbers are 1-based everywhere, the same numbers validate_session.py prints
and `grep -n` shows: line 1 is the session header, line 2 is the first line after it.
Every edit helper returns a NEW list and leaves its input alone, so calls can be chained:

    import conformance_base as cb

    def make(base):                      # base: lines of unity/tools/samples/s_sample_peg.jsonl
        n = cb.event_line(base, "task_end")
        return cb.drop_line(base, n)     # session with no task_end

A mutation that needs bytes the line helpers cannot express (BOM, CRLF, a cut-off last
line, invalid UTF-8) returns bytes: see to_bytes().
"""
import copy
import importlib.util
import json
import os
import sys
from pathlib import Path

sys.dont_write_bytecode = True  # never leave __pycache__ in a checkout

HERE = Path(__file__).resolve().parent
ENV_REPO = "CONFORMANCE_REPO"                # set by run_matrix.py before modules are imported
ENV_SCORER_ROOT = "CONFORMANCE_SCORER_ROOT"  # empty or unset: no scorer root given

SAMPLE_REL = "unity/tools/samples/s_sample_peg.jsonl"            # generator output, seed 1, practice
RECORDING_REL = "unity/tools/samples/s_20261205_052700.jsonl"    # written by the Unity build in Play mode
GENERATOR_REL = "unity/tools/gen_peg_session.py"

EXPECT_VALUES = ("valid", "invalid", "unclear")


class Skip(Exception):
    """Raise from make() when a mutation does not apply to this run (for example no scorer root).
    The row is reported as skipped with the message as the reason."""


# ---------------------------------------------------------------------------
# Where things are
# ---------------------------------------------------------------------------

def repo_root():
    """The repo under test: --repo, or the checkout this file lives in."""
    env = os.environ.get(ENV_REPO)
    return Path(env) if env else HERE.parents[3]


def scorer_root():
    """The --scorer-root checkout as a Path, or None when the run has none."""
    env = os.environ.get(ENV_SCORER_ROOT)
    return Path(env) if env else None


def sample_path():
    return repo_root() / SAMPLE_REL


def recording_path():
    return repo_root() / RECORDING_REL


# ---------------------------------------------------------------------------
# Loading sessions
# ---------------------------------------------------------------------------

def read_bytes(path):
    with open(path, "rb") as f:
        return f.read()


def split_lines(data):
    """Bytes of a .jsonl file -> list of text lines without line ends (UTF-8, LF only)."""
    lines = data.decode("utf-8").split("\n")
    if lines and lines[-1] == "":
        lines.pop()
    return lines


def read_lines(path):
    return split_lines(read_bytes(path))


def load_baseline():
    """A fresh list of the lines of the baseline session (unity/tools/samples/s_sample_peg.jsonl).
    This is what run_matrix.py passes to every make()."""
    return read_lines(sample_path())


def load_baseline_bytes():
    return read_bytes(sample_path())


def load_recording():
    """Lines of the session the Unity build recorded in Play mode (integer-looking numbers such as
    "t":0, task_end at the same t as the last step). Use it when a mutation should start from what
    Unity really writes."""
    return read_lines(recording_path())


def load_generated(seed=1, mode="practice", session_id="s_sample_peg", user_id="u_01"):
    """Lines from unity/tools/gen_peg_session.py generate_lines(), imported from the repo under test."""
    path = repo_root() / GENERATOR_REL
    spec = importlib.util.spec_from_file_location("_conformance_gen_peg_session", path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return list(module.generate_lines(seed, mode, session_id, user_id))


def scorer_file(rel):
    """Path of a file inside the scorer root. Raises Skip when there is no root or no such file."""
    root = scorer_root()
    if root is None:
        raise Skip("no --scorer-root given")
    path = root / rel
    if not path.is_file():
        raise Skip(f"scorer root has no {rel}")
    return path


def load_scorer_session(name="fake_peg.jsonl"):
    """Lines of <scorer-root>/sessions/<name> (C's fake sessions). Raises Skip when absent."""
    return read_lines(scorer_file(f"sessions/{name}"))


# ---------------------------------------------------------------------------
# Parse and dump
# ---------------------------------------------------------------------------

def parse(line):
    """One line of text -> Python object (plain json.loads)."""
    return json.loads(line)


def dump(obj):
    """Python object -> one line, compact, the way gen_peg_session.py and Unity write it."""
    return json.dumps(obj, separators=(",", ":"))


def as_line(value):
    """A str is used verbatim (it may be deliberately broken JSON); anything else is dumped."""
    return value if isinstance(value, str) else dump(value)


def parse_all(lines):
    return [parse(line) for line in lines]


def header(lines):
    return parse(lines[0])


def to_bytes(lines, newline="\n", trailing_newline=True, bom=False):
    """Lines -> the bytes of a session file. Use it to return bytes from make() for byte-level
    cases: newline="\\r\\n", trailing_newline=False, bom=True, or slice the result to truncate."""
    data = newline.join(lines).encode("utf-8")
    if trailing_newline:
        data += newline.encode("utf-8")
    return (b"\xef\xbb\xbf" if bom else b"") + data


# ---------------------------------------------------------------------------
# Finding lines (all return 1-based line numbers)
# ---------------------------------------------------------------------------

def _objects(lines):
    for n, line in enumerate(lines, 1):
        try:
            obj = json.loads(line)
        except ValueError:
            continue
        if isinstance(obj, dict):
            yield n, obj


def find_lines(lines, pred):
    """Line numbers of every line whose parsed object satisfies pred(obj). Unparseable lines are skipped."""
    return [n for n, obj in _objects(lines) if pred(obj)]


def event_lines(lines, event=None):
    """Line numbers of event lines. `event` matches the whole string ("task_end",
    "step_complete:transfer_out") or just the part before the colon ("step_complete")."""
    def match(obj):
        ev = obj.get("event")
        if not isinstance(ev, str):
            return False
        return event is None or ev == event or ev.partition(":")[0] == event
    return find_lines(lines, match)


def event_line(lines, event, nth=1):
    """Line number of the nth (1-based) matching event line. LookupError if there is none."""
    found = event_lines(lines, event)
    if len(found) < nth:
        raise LookupError(f"no event line #{nth} matching {event!r}")
    return found[nth - 1]


def pose_lines(lines, tool=None):
    """Line numbers of pose lines (lines with "pos"), optionally for one tool."""
    return find_lines(lines, lambda o: "pos" in o and "event" not in o and (tool is None or o.get("tool") == tool))


def pose_line(lines, tool=None, nth=1):
    found = pose_lines(lines, tool)
    if len(found) < nth:
        raise LookupError(f"no pose line #{nth} for tool {tool!r}")
    return found[nth - 1]


def last_t(lines):
    """Largest numeric `t` in the session (0.0 if none)."""
    best = 0.0
    for _, obj in _objects(lines):
        t = obj.get("t")
        if isinstance(t, (int, float)) and not isinstance(t, bool) and t == t and t > best:
            best = float(t)
    return best


# ---------------------------------------------------------------------------
# Edits (all take 1-based line numbers and return a new list)
# ---------------------------------------------------------------------------

def _check(lines, n, allow_end=False):
    top = len(lines) + (1 if allow_end else 0)
    if not isinstance(n, int) or isinstance(n, bool) or not 1 <= n <= top:
        raise IndexError(f"line number {n!r} out of range 1..{top}")


def replace_line(lines, n, value):
    """Line n becomes `value` (str verbatim, or an object that is dumped)."""
    _check(lines, n)
    out = list(lines)
    out[n - 1] = as_line(value)
    return out


def edit_line(lines, n, fn):
    """Parse line n, call fn(obj), write back what fn returns (or the edited obj if it returns None)."""
    _check(lines, n)
    obj = parse(lines[n - 1])
    result = fn(obj)
    return replace_line(lines, n, obj if result is None else result)


def set_field(lines, n, key, value):
    """Set obj[key] = value on line n (the key is added at the end if it is new)."""
    def apply(obj):
        obj[key] = copy.deepcopy(value)
    return edit_line(lines, n, apply)


def del_field(lines, n, key):
    """Remove `key` from line n. KeyError if the line does not have it."""
    def apply(obj):
        del obj[key]
    return edit_line(lines, n, apply)


def rename_field(lines, n, old, new):
    """Rename a key on line n, keeping its position and value."""
    def apply(obj):
        if old not in obj:
            raise KeyError(old)
        return {(new if k == old else k): v for k, v in obj.items()}
    return edit_line(lines, n, apply)


def set_header(lines, **fields):
    """Set header fields: set_header(base, mode="assessed", session_id="s_x")."""
    def apply(obj):
        obj.update(copy.deepcopy(fields))
    return edit_line(lines, 1, apply)


def drop_line(lines, n):
    _check(lines, n)
    return list(lines[:n - 1]) + list(lines[n:])


def drop_lines(lines, numbers):
    """Drop several lines given by their (original) line numbers."""
    gone = set(numbers)
    for n in gone:
        _check(lines, n)
    return [line for i, line in enumerate(lines, 1) if i not in gone]


def insert_line(lines, n, value):
    """Insert so that the new line IS line n (the old line n moves down). n = len(lines)+1 appends."""
    _check(lines, n, allow_end=True)
    return list(lines[:n - 1]) + [as_line(value)] + list(lines[n - 1:])


def append_line(lines, value):
    return list(lines) + [as_line(value)]


def swap_lines(lines, a, b):
    _check(lines, a)
    _check(lines, b)
    out = list(lines)
    out[a - 1], out[b - 1] = out[b - 1], out[a - 1]
    return out


def truncate_after(lines, n):
    """Keep lines 1..n."""
    _check(lines, n)
    return list(lines[:n])


def map_objects(lines, fn, first=2):
    """Apply fn(obj) to every parseable object line from line `first` on (default: skip the header).
    fn edits in place or returns a replacement; return the string "DROP" to remove the line."""
    out = list(lines[:first - 1])
    for line in lines[first - 1:]:
        try:
            obj = json.loads(line)
        except ValueError:
            out.append(line)
            continue
        if not isinstance(obj, dict):
            out.append(line)
            continue
        result = fn(obj)
        if isinstance(result, str) and result == "DROP":
            continue
        out.append(dump(obj if result is None else result))
    return out
