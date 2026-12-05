#!/usr/bin/env python3
"""Cross-tool conformance matrix for Contract 2 session files.

Question it answers: for the same session file, do B's validator, C's scorer and the replay
loaders agree with each other and with what the contract text says?

    python3 run_matrix.py [--repo ROOT] [--scorer-root ROOT] [--only FAMILY] [--id GLOB]
                          [--dump-dir DIR] [--out DIR] [--timeout S] [--jobs N] [--list] [--strict]

It imports every mutations_*.py beside this file, builds each mutated session, writes it to
its own folder as <session_id>.jsonl, and runs every consumer on it in a subprocess.
Output: matrix.json and matrix.md in --out (default: the current folder is NOT written; without
--out the markdown goes to stdout only).

Consumers (see README.md):
  b_validator      python3 <repo>/unity/tools/validate_session.py <file>
  c_scorer         python3 -m edu.scorer <file>            (cwd = --scorer-root)
  b_replay_loader  replay_server.load_session(<file>)      (imported with `websockets` stubbed)
  c_web_attempt    edu.app.server.Library.attempt(<id>)    (what GET /api/attempts/<id> serves)

Standard library only. Never opens a network port. Never writes into --repo or --scorer-root
(child processes run with PYTHONDONTWRITEBYTECODE=1).

Exit code: 0 matrix written; 1 a mutation module or make() failed; 2 usage error;
3 with --strict when any row is marked.
"""
import sys

sys.dont_write_bytecode = True  # before importing anything from a checkout

import argparse  # noqa: E402
import concurrent.futures  # noqa: E402
import fnmatch  # noqa: E402
import hashlib  # noqa: E402
import importlib.util  # noqa: E402
import json  # noqa: E402
import os  # noqa: E402
import re  # noqa: E402
import shutil  # noqa: E402
import subprocess  # noqa: E402
import tempfile  # noqa: E402
import traceback  # noqa: E402
import types  # noqa: E402
from pathlib import Path  # noqa: E402

HERE = Path(__file__).resolve().parent
DEFAULT_REPO = HERE.parents[3]  # <repo>/unity/cs-tests/review-repros/conformance
PY = sys.executable or "python3"

REQUIRED_KEYS = ("id", "family", "description", "contract_ref", "expect", "make")
OPTIONAL_KEYS = ("aux", "args", "note")
EXPECT_VALUES = ("valid", "invalid", "unclear")
ID_RE = re.compile(r"^[a-z0-9][a-z0-9_.\-]{0,79}$")
FAMILY_RE = re.compile(r"^[a-z0-9][a-z0-9_\-]{0,39}$")
SAFE_FILE_STEM = re.compile(r"^[A-Za-z0-9_][A-Za-z0-9_.\-]{0,99}$")
FALLBACK_STEM = "session"
CONSUMER_IDS = ("b_validator", "c_scorer", "b_replay_loader", "c_web_attempt")
NON_ACCEPT = ("reject", "error", "crash", "timeout")
FAULTS = ("error", "crash", "timeout")


# ===========================================================================
# Probe mode: tiny in-process consumers, run as a child of the matrix
#   run_matrix.py --probe b_replay_loader --repo ROOT FILE
#   run_matrix.py --probe c_web_attempt --scorer-root ROOT [--contracts D] [--assets D] FILE
# Exit codes: 0 accepted, 2 rejected with a message, 3 not served, 4 unhandled exception.
# ===========================================================================

def _network_disabled(*_args, **_kwargs):
    raise RuntimeError("conformance probe: network calls are disabled")


def _stub_websockets():
    """replay_server.py imports `websockets` at the top. load_session() does not use it, so the
    probe puts inert stand-ins in sys.modules: the import then needs no third-party package and
    the module cannot open a socket even by accident."""
    root = types.ModuleType("websockets")
    root.__path__ = []
    aio = types.ModuleType("websockets.asyncio")
    aio.__path__ = []
    server = types.ModuleType("websockets.asyncio.server")
    server.broadcast = _network_disabled
    server.serve = _network_disabled
    exc = types.ModuleType("websockets.exceptions")
    exc.ConnectionClosed = type("ConnectionClosed", (Exception,), {})
    sys.modules.update({"websockets": root, "websockets.asyncio": aio,
                        "websockets.asyncio.server": server, "websockets.exceptions": exc})


def probe_replay_loader(repo, session):
    """What `replay_server.py <file>` does before it opens its socket: load_session(), then the
    empty-stream check in amain(). Errors main() would catch (OSError, ValueError) exit 2."""
    _stub_websockets()
    sys.path.insert(0, str(Path(repo) / "unity" / "tools"))
    import replay_server  # noqa: PLC0415 (import after the stubs, on purpose)
    try:
        header, timed = replay_server.load_session(str(session))
        if not timed:
            raise ValueError("session has no pose or event lines")  # same text as amain()
    except (OSError, ValueError) as err:
        print(f"ERROR: {type(err).__name__}: {err}", file=sys.stderr)
        return 2
    times = [t for t, _ in timed]
    finite = [t for t in times if t == t and abs(t) != float("inf")]
    print(json.dumps({
        "lines_after_header": len(timed),
        "t_first": times[0], "t_last": times[-1],
        "t_min": min(finite) if finite else None, "t_max": max(finite) if finite else None,
        "non_finite_t": len(times) - len(finite),
        "t_decreases": sum(1 for a, b in zip(times, times[1:]) if b < a),
        "negative_t": sum(1 for t in finite if t < 0),
        "header_bytes": len(header.encode("utf-8", "replace")),
    }, allow_nan=True))
    return 0


def probe_web_attempt(scorer_root, session, contracts=None, assets=None):
    """What the web app answers for GET /api/attempts/<file stem>, without a server:
    edu.app.server.Library.attempt() with make_server()'s default folders, then the same
    strict JSON dump Handler._json() does."""
    root = Path(scorer_root)
    sys.path.insert(0, str(root))
    from edu.app import server  # noqa: PLC0415
    session = Path(session)
    session_id = session.stem
    if not server.SESSION_ID.fullmatch(session_id):
        print(f"NOT SERVED: file stem {session_id!r} is not a session ID for the app (HTTP 400)", file=sys.stderr)
        return 3
    library = server.Library([session.parent], [root / "edu" / "fixtures"],
                             Path(contracts) if contracts else root / "contracts",
                             Path(assets) if assets else root / "assets")
    try:
        detail = library.attempt(session_id)
        if detail is None:
            print(f"NOT SERVED: the app does not list {session.name} (HTTP 404)", file=sys.stderr)
            return 3
        if "error" in detail:
            print(f"LISTED WITH ERROR: {detail['error']}", file=sys.stderr)
            return 2
        json.dumps(detail, allow_nan=False)
    except Exception as err:  # the app turns any exception into HTTP 500 (Handler.do_GET)
        print(f"HTTP 500: {type(err).__name__}: {err}", file=sys.stderr)
        traceback.print_exc()
        return 4
    score = detail["score"]
    print(json.dumps({
        "pass": score.get("pass"), "metrics": score.get("metrics"), "flags": score.get("flags"),
        "assists": score.get("assists"), "quiz": score.get("quiz"),
        "events": len(detail.get("events", [])),
        "path_points": {tool: len(points) for tool, points in sorted(detail.get("paths", {}).items())},
        "start": detail.get("start"), "end": detail.get("end"),
        "has_overlay_log": detail.get("has_overlay_log"),
    }))
    return 0


def probe_main(argv):
    ap = argparse.ArgumentParser(prog="run_matrix.py --probe")
    ap.add_argument("--probe", required=True, choices=["b_replay_loader", "c_web_attempt"])
    ap.add_argument("--repo", type=Path, default=DEFAULT_REPO)
    ap.add_argument("--scorer-root", type=Path)
    ap.add_argument("--contracts", type=Path)
    ap.add_argument("--assets", type=Path)
    ap.add_argument("file", type=Path)
    a = ap.parse_args(argv)
    if a.probe == "b_replay_loader":
        return probe_replay_loader(a.repo, a.file)
    if a.scorer_root is None:
        ap.error("--probe c_web_attempt needs --scorer-root")
    return probe_web_attempt(a.scorer_root, a.file, a.contracts, a.assets)


# ===========================================================================
# Consumers
# ===========================================================================

def _first(text, limit=160):
    line = " ".join(text.split())
    return line if len(line) <= limit else line[:limit - 3] + "..."


def classify_validator(rc, out, err):
    summary = {}
    errors = re.findall(r":(\d+): error: (.*)", out)
    warnings = re.findall(r":(\d+): warning: (.*)", out)
    summary["errors_shown"] = len(errors)
    summary["warnings"] = len(warnings)
    if errors:
        summary["first_error"] = {"line": int(errors[0][0]), "message": errors[0][1]}
    if warnings:
        summary["first_warning"] = {"line": int(warnings[0][0]), "message": warnings[0][1]}
    if rc == 0:
        m = re.search(r"OK: .*: (\d+) pose lines, (\d+) events, last t=(\S+), (\d+) warning", out)
        if m:
            summary.update(pose_lines=int(m.group(1)), events=int(m.group(2)), last_t=m.group(3).rstrip(","))
        note = f"{len(warnings)} warning(s): {warnings[0][1]}" if warnings else ""
        return "accept", note, summary
    if rc == 1:
        m = re.search(r"FAIL: (\d+) error\(s\)", out)
        total = int(m.group(1)) if m else len(errors)
        summary["errors"] = total
        first = f"line {errors[0][0]}: {errors[0][1]}" if errors else _first(out)
        return "reject", f"{total} error(s); {first}", summary
    if "Traceback (most recent call last)" in err:
        return "crash", _first(err.strip().splitlines()[-1] if err.strip() else ""), summary
    return "error", _first(err or out), summary  # exit 2: the tool could not load a file or an option


def classify_scorer(rc, out, err):
    if rc == 0:
        try:
            score = json.loads(out)
        except ValueError:
            return "error", "exit 0 but stdout is not one JSON object", {}
        if not isinstance(score, dict):
            return "error", "exit 0 but stdout is not a JSON object", {}
        flags = score.get("flags") or []
        note = f"pass={json.dumps(score.get('pass'))}"
        if flags:
            note += "; flags: " + ", ".join(str(f) for f in flags)
        return "accept", note, {"score": score}
    if "Traceback (most recent call last)" in err:
        return "crash", _first(err.strip().splitlines()[-1]), {}
    if rc == 2 and err.lstrip().startswith("scorer:"):
        return "reject", _first(err.strip()[len("scorer:"):]), {}
    if rc == 2:
        return "error", _first(err or out), {}  # argparse usage error
    return "crash", _first(err or out), {}


def classify_probe(rc, out, err):
    summary = {}
    if rc == 0:
        try:
            summary = json.loads(out)
        except ValueError:
            return "error", "probe exit 0 but stdout is not JSON", {}
        note = ""
        if "t_decreases" in summary:  # replay loader: hazards it lets through
            parts = [f"{key}={summary[key]}" for key in ("t_decreases", "non_finite_t", "negative_t") if summary.get(key)]
            note = ", ".join(parts)
        elif "flags" in summary:
            note = f"pass={json.dumps(summary.get('pass'))}"
        return "accept", note, summary
    first = _first(err.strip().splitlines()[0]) if err.strip() else _first(out)
    if rc in (2, 3):
        return "reject", first, {"not_served": rc == 3}
    return "crash", first, {}


class Consumer:
    def __init__(self, cid, label, shown, available, skip_reason, argv, cwd, classify):
        self.id, self.label, self.shown = cid, label, shown
        self.available, self.skip_reason = available, skip_reason
        self.argv, self.cwd, self.classify = argv, cwd, classify


def build_consumers(repo, scorer_root):
    me = str(HERE / "run_matrix.py")
    validator = repo / "unity" / "tools" / "validate_session.py"
    replay = repo / "unity" / "tools" / "replay_server.py"
    out = []

    out.append(Consumer(
        "b_validator", "B validator", "python3 <repo>/unity/tools/validate_session.py <file>",
        validator.is_file(), "" if validator.is_file() else f"no {validator}",
        lambda session, extra: [PY, str(validator), str(session)] + extra,
        lambda session: session.parent, classify_validator))

    if scorer_root is None:
        ok, why = False, "no --scorer-root given"
    elif not (scorer_root / "edu" / "scorer" / "__main__.py").is_file():
        ok, why = False, f"no edu/scorer/__main__.py under {scorer_root}"
    else:
        ok, why = True, ""
    out.append(Consumer(
        "c_scorer", "C scorer", "cd <scorer-root> && python3 -m edu.scorer <file>",
        ok, why,
        lambda session, extra: [PY, "-m", "edu.scorer", str(session)] + extra,
        lambda session: scorer_root, classify_scorer))

    ok, why = replay.is_file(), "" if replay.is_file() else f"no {replay}"
    if ok and "def load_session(" not in replay.read_text(encoding="utf-8", errors="replace"):
        ok, why = False, "replay_server.py has no load_session() to call without a socket"
    out.append(Consumer(
        "b_replay_loader", "B replay loader",
        "python3 run_matrix.py --probe b_replay_loader --repo <repo> <file>",
        ok, why,
        lambda session, extra: [PY, me, "--probe", "b_replay_loader", "--repo", str(repo), str(session)],
        lambda session: session.parent, classify_probe))

    if scorer_root is None:
        ok, why = False, "no --scorer-root given"
    elif not (scorer_root / "edu" / "app" / "server.py").is_file():
        ok, why = False, f"no edu/app/server.py under {scorer_root} (this branch has no web app)"
    else:
        ok, why = True, ""
    out.append(Consumer(
        "c_web_attempt", "C web app attempt",
        "python3 run_matrix.py --probe c_web_attempt --scorer-root <scorer-root> <file>",
        ok, why,
        lambda session, extra: [PY, me, "--probe", "c_web_attempt", "--scorer-root", str(scorer_root)]
        + extra + [str(session)],
        lambda session: session.parent, classify_probe))
    return out


def child_env():
    env = dict(os.environ)
    env["PYTHONDONTWRITEBYTECODE"] = "1"
    env["PYTHONIOENCODING"] = "utf-8"
    env["PYTHONHASHSEED"] = "0"
    return env


def head(text, n, width=300):
    lines = text.splitlines()
    shown = [line if len(line) <= width else line[:width - 3] + "..." for line in lines[:n]]
    if len(lines) > n:
        shown.append(f"... ({len(lines) - n} more lines)")
    return shown


def run_consumer(consumer, session, extra, timeout, head_lines):
    argv = consumer.argv(session, extra)
    cwd = consumer.cwd(session)
    result = {"exit_code": None, "argv": argv, "cwd": str(cwd)}
    try:
        done = subprocess.run(argv, cwd=str(cwd), env=child_env(), stdin=subprocess.DEVNULL,
                              capture_output=True, timeout=timeout)
    except subprocess.TimeoutExpired as exc:
        result.update(verdict="timeout", note=f"no answer in {timeout:g} s",
                      stdout_head=head((exc.stdout or b"").decode("utf-8", "replace"), head_lines),
                      stderr_head=head((exc.stderr or b"").decode("utf-8", "replace"), head_lines), summary={})
        return result
    except OSError as exc:
        result.update(verdict="error", note=f"could not start: {exc}", stdout_head=[], stderr_head=[], summary={})
        return result
    out = done.stdout.decode("utf-8", "replace")
    err = done.stderr.decode("utf-8", "replace")
    verdict, note, summary = consumer.classify(done.returncode, out, err)
    # Notes go in a table cell: name the file, do not repeat its long path.
    note = note.replace(str(session), "<file>").replace(str(session.parent), "<dir>")
    result.update(exit_code=done.returncode, verdict=verdict, note=note, summary=summary,
                  stdout_head=head(out, head_lines), stderr_head=head(err, head_lines))
    return result


# ===========================================================================
# Mutation modules
# ===========================================================================

def discover(folder):
    """Import every mutations_*.py in `folder`. Returns (entries, load_errors)."""
    entries, problems, seen = [], [], {}
    for path in sorted(folder.glob("mutations_*.py")):
        name = path.stem
        try:
            spec = importlib.util.spec_from_file_location(name, path)
            module = importlib.util.module_from_spec(spec)
            sys.modules[name] = module
            spec.loader.exec_module(module)
            listed = getattr(module, "MUTATIONS")
            if not isinstance(listed, (list, tuple)):
                raise TypeError("MUTATIONS must be a list of dicts")
        except Exception as exc:  # a broken module must not hide the others
            problems.append({"module": path.name, "error": f"{type(exc).__name__}: {exc}",
                             "traceback": traceback.format_exc(limit=4)})
            continue
        for index, entry in enumerate(listed):
            where = f"{path.name} MUTATIONS[{index}]"
            bad = check_entry(entry)
            if not bad and entry["id"] in seen:
                bad = f"duplicate id {entry['id']!r} (also in {seen[entry['id']]})"
            if bad:
                problems.append({"module": path.name, "error": f"{where}: {bad}"})
                continue
            seen[entry["id"]] = where
            entries.append((path.name, entry))
    return entries, problems


def check_entry(entry):
    if not isinstance(entry, dict):
        return "entry is not a dict"
    missing = [key for key in REQUIRED_KEYS if key not in entry]
    if missing:
        return f"missing key(s) {missing}"
    unknown = sorted(set(entry) - set(REQUIRED_KEYS) - set(OPTIONAL_KEYS))
    if unknown:
        return f"unknown key(s) {unknown} (allowed: {list(REQUIRED_KEYS + OPTIONAL_KEYS)})"
    if not isinstance(entry["id"], str) or not ID_RE.match(entry["id"]):
        return f"id {entry['id']!r} must match {ID_RE.pattern}"
    if not isinstance(entry["family"], str) or not FAMILY_RE.match(entry["family"]):
        return f"family {entry['family']!r} must match {FAMILY_RE.pattern}"
    for key in ("description", "contract_ref"):
        if not isinstance(entry[key], str) or not entry[key].strip():
            return f"'{key}' must be a non-empty string"
    if entry["expect"] not in EXPECT_VALUES:
        return f"expect {entry['expect']!r} must be one of {list(EXPECT_VALUES)}"
    if not callable(entry["make"]):
        return "'make' must be callable: make(base_lines) -> list of str, or bytes"
    aux = entry.get("aux", {})
    if not isinstance(aux, dict):
        return "'aux' must be a dict of {relative file name: content}"
    for name in aux:
        parts = Path(name).parts if isinstance(name, str) else ("..",)
        if not name or Path(name).is_absolute() or ".." in parts:
            return f"aux file name {name!r} must be a relative path with no '..'"
    args = entry.get("args", {})
    if not isinstance(args, dict):
        return "'args' must be a dict of {consumer id: [extra command line arguments]}"
    for cid, extra in args.items():
        if cid not in CONSUMER_IDS:
            return f"'args' names unknown consumer {cid!r} (known: {list(CONSUMER_IDS)})"
        if not isinstance(extra, (list, tuple)) or not all(isinstance(x, str) for x in extra):
            return f"'args[{cid!r}]' must be a list of strings"
    return ""


def session_bytes(made):
    """What make() returned -> bytes of the session file."""
    if isinstance(made, (bytes, bytearray)):
        return bytes(made)
    if isinstance(made, (list, tuple)):
        for index, line in enumerate(made):
            if not isinstance(line, str):
                raise TypeError(f"make() returned a list whose item {index} is {type(line).__name__}, not str")
        try:
            return "".join(line + "\n" for line in made).encode("utf-8")
        except UnicodeEncodeError as exc:
            raise TypeError(f"lines cannot be written as UTF-8 ({exc}); return bytes instead") from None
    raise TypeError(f"make() must return a list of str or bytes, got {type(made).__name__}")


def file_stem(data):
    """<session_id> from the header when it is a safe file name, else 'session'."""
    first = data.split(b"\n", 1)[0]
    try:
        header = json.loads(first.decode("utf-8"))
    except (ValueError, RecursionError):
        return FALLBACK_STEM, "header is not readable JSON"
    sid = header.get("session_id") if isinstance(header, dict) else None
    if isinstance(sid, str) and SAFE_FILE_STEM.match(sid):
        return sid, ""
    return FALLBACK_STEM, f"header session_id {sid!r} is not usable as a file name"


def write_aux(folder, aux):
    for name, content in aux.items():
        target = folder / name
        target.parent.mkdir(parents=True, exist_ok=True)
        if isinstance(content, (bytes, bytearray)):
            target.write_bytes(bytes(content))
        elif isinstance(content, str):
            target.write_bytes(content.encode("utf-8"))
        else:
            target.write_bytes((json.dumps(content, indent=1) + "\n").encode("utf-8"))


def substitute(args, session, repo, scorer_root):
    table = {"{dir}": str(session.parent), "{session}": str(session), "{repo}": str(repo),
             "{scorer_root}": str(scorer_root) if scorer_root else ""}
    out = []
    for arg in args:
        for token, value in table.items():
            arg = arg.replace(token, value)
        out.append(arg)
    return out


# ===========================================================================
# The matrix
# ===========================================================================

def judge(row, consumers):
    """Fill in accepts / rejects / marks from the per-consumer verdicts."""
    ran = {c.id: row["results"][c.id] for c in consumers if row["results"][c.id]["verdict"] != "skipped"}
    accepts = [cid for cid, r in ran.items() if r["verdict"] == "accept"]
    rejects = [cid for cid, r in ran.items() if r["verdict"] in NON_ACCEPT]
    faults = [cid for cid, r in ran.items() if r["verdict"] in FAULTS]
    if row["expect"] == "valid":
        mismatch = list(rejects)
    elif row["expect"] == "invalid":
        mismatch = list(accepts)
    else:
        mismatch = []
    row.update(accepts=accepts, rejects=rejects, faults=faults,
               consumers_disagree=bool(accepts and rejects), expect_mismatch=mismatch)
    row["marked"] = bool(row["consumers_disagree"] or mismatch or faults)


def git_info(root):
    info = {"path": str(root)}
    for key, args in (("commit", ["rev-parse", "--short", "HEAD"]), ("branch", ["rev-parse", "--abbrev-ref", "HEAD"])):
        try:
            done = subprocess.run(["git", "-C", str(root)] + args, capture_output=True, timeout=10,
                                  stdin=subprocess.DEVNULL)
            info[key] = done.stdout.decode("utf-8", "replace").strip() if done.returncode == 0 else None
        except (OSError, subprocess.TimeoutExpired):
            info[key] = None
    return info


def shell_quote(arg):
    return arg if re.fullmatch(r"[A-Za-z0-9_./:=<>@+\-]+", arg) else "'" + arg.replace("'", "'\\''") + "'"


def shown_command(consumer, argv, cwd, work, kept):
    """Command line for the report. Kept files (--dump-dir) show real paths; temp files show <tmp>."""
    def fix(text):
        return text if kept else text.replace(str(work), "<tmp>")
    text = " ".join(["python3"] + [shell_quote(fix(arg)) for arg in argv[1:]])
    if consumer.id == "c_scorer":  # `-m edu.scorer` only resolves from the scorer root
        text = f"cd {shell_quote(fix(cwd))} && {text}"
    return text


def md_cell(text):
    return str(text).replace("|", "\\|").replace("\n", " ")


def verdict_text(result):
    verdict = result["verdict"]
    if verdict == "skipped":
        return "-"
    word = verdict.upper() if verdict in FAULTS else verdict
    code = result.get("exit_code")
    text = word if code in (0, None) else f"{word} ({code})"
    note = result.get("note") or ""
    if len(note) > 110:
        note = note[:107] + "..."
    return f"{text}: {note}" if note else text


def mark_text(row):
    if row["status"] != "ran":
        return row["status"].upper()
    marks = []
    if row["consumers_disagree"]:
        marks.append("SPLIT")
    if row["expect_mismatch"]:
        marks.append("EXPECT: " + ", ".join(row["expect_mismatch"]))
    if row["faults"]:
        marks.append("FAULT: " + ", ".join(row["faults"]))
    if row.get("noop"):
        marks.append("NO-OP")
    return "; ".join(marks)


def render_markdown(matrix, consumers):
    rows = matrix["rows"]
    ran = [r for r in rows if r["status"] == "ran"]
    lines = ["# Conformance matrix", ""]
    repo, scorer = matrix["repo"], matrix["scorer_root"]
    lines.append(f"- Repo under test: `{repo['path']}` (commit {repo.get('commit')}, branch {repo.get('branch')})")
    if scorer:
        lines.append(f"- Scorer root: `{scorer['path']}` (commit {scorer.get('commit')}, branch {scorer.get('branch')})")
    else:
        lines.append("- Scorer root: none given. `c_scorer` and `c_web_attempt` were skipped.")
    lines.append(f"- Python {matrix['python']}. Families run: {', '.join(matrix['families']) or 'none'}.")
    lines.append(f"- Rows: {len(rows)} ({len(ran)} ran, {sum(1 for r in rows if r['status'] == 'skipped')} skipped, "
                 f"{sum(1 for r in rows if r['status'] == 'make_error')} make errors). "
                 f"Marked: {sum(1 for r in ran if r['marked'])}.")
    lines.append("- Results depend on the scorer branch given with `--scorer-root`. Rerun after either side changes.")
    lines += ["", "## Consumers", "", "| id | what runs | status |", "|---|---|---|"]
    for c in matrix["consumers"]:
        status = "ran" if c["available"] else f"SKIPPED: {c['skip_reason']}"
        lines.append(f"| `{c['id']}` | `{md_cell(c['command'])}` | {md_cell(status)} |")
    lines += ["", "## How to read it", "",
              "- `accept`: the consumer took the file (exit 0). `reject`: it refused it with a message. "
              "Text after the colon is the consumer's own first message, or the scorer's `pass` and `flags`.",
              "- `ERROR`, `CRASH`, `TIMEOUT`: the consumer did not answer cleanly. Counted as not accepting.",
              "- `expect` is what the contract text says about the file: `valid`, `invalid` or `unclear`.",
              "- Mark `SPLIT`: consumers disagree with each other. Mark `EXPECT: x`: consumer x disagrees with "
              "`expect`. Mark `FAULT: x`: consumer x errored, crashed or timed out.",
              "- An accept from the scorer can still carry flags (for example `no_task_end`). Read the cell.",
              "- Mark `NO-OP`: the mutated file has the same bytes as the baseline sample and the mutation passes "
              "no extra files or arguments. The mutation probably did not apply. Not counted as marked.",
              "", "## Matrix", ""]
    ids = [c.id for c in consumers]
    lines.append("| mutation | family | expect | " + " | ".join(f"`{cid}`" for cid in ids) + " | mark |")
    lines.append("|---|---|---|" + "---|" * len(ids) + "---|")
    for row in rows:
        if row["status"] == "ran":
            cells = [md_cell(verdict_text(row["results"][cid])) for cid in ids]
        else:
            cells = [md_cell(row.get("reason", ""))] + [""] * (len(ids) - 1)
        mark = mark_text(row)
        lines.append(f"| `{row['id']}` | {row['family']} | {row['expect']} | " + " | ".join(cells)
                     + f" | {('**' + md_cell(mark) + '**') if mark else ''} |")
    if matrix["load_errors"]:
        lines += ["", "## Harness problems", ""]
        for problem in matrix["load_errors"]:
            lines.append(f"- `{problem['module']}`: {md_cell(problem['error'])}")
    lines += ["", "## What each mutation is", "", "| mutation | contract | description | file |", "|---|---|---|---|"]
    for row in rows:
        session = row.get("session") or {}
        where = f"`{session['path']}`" if session.get("path") else (f"`{session.get('file_name')}`" if session else "")
        lines.append(f"| `{row['id']}` | {md_cell(row['contract_ref'])} | {md_cell(row['description'])} | {where} |")
    marked = [r for r in ran if r["marked"]]
    if marked:
        lines += ["", "## Marked rows in detail", ""]
        for row in marked:
            lines += [f"### `{row['id']}` ({mark_text(row)})", "",
                      f"{row['description']} Contract: {row['contract_ref']}. Expect: {row['expect']}.", ""]
            for cid in ids:
                result = row["results"][cid]
                if result["verdict"] == "skipped":
                    continue
                lines.append(f"- `{cid}`: {result['verdict']}, exit {result.get('exit_code')}. `{result['command']}`")
                shown = (result.get("stderr_head") or [])[:4] if result["verdict"] != "accept" else []
                shown = shown or (result.get("stdout_head") or [])[:3]
                if shown:
                    lines.append("")
                    lines.append("  ```")
                    lines += ["  " + line for line in shown]
                    lines.append("  ```")
            lines.append("")
    lines += ["", "## Rerun", "", "```", matrix["rerun"], "```", ""]
    return "\n".join(lines)


def main(argv=None):
    argv = sys.argv[1:] if argv is None else argv
    if "--probe" in argv:
        return probe_main(argv)
    ap = argparse.ArgumentParser(description="Cross-tool conformance matrix for Contract 2 session files.")
    ap.add_argument("--repo", type=Path, default=DEFAULT_REPO,
                    help="repo whose unity/tools are under test (default: the checkout holding this script)")
    ap.add_argument("--scorer-root", type=Path,
                    help="checkout holding edu/scorer (C's branch). Without it the scorer columns are skipped")
    ap.add_argument("--only", action="append", default=[], metavar="FAMILY",
                    help="run only this family (repeatable, or comma-separated)")
    ap.add_argument("--id", action="append", default=[], metavar="GLOB", help="run only mutation ids matching this glob")
    ap.add_argument("--dump-dir", type=Path, help="keep every mutated file here, one folder per mutation")
    ap.add_argument("--out", type=Path, help="folder for matrix.json and matrix.md")
    ap.add_argument("--timeout", type=float, default=60.0, help="seconds per consumer per file (default 60)")
    ap.add_argument("--jobs", type=int, default=min(8, os.cpu_count() or 2), help="consumers run in parallel")
    ap.add_argument("--head-lines", type=int, default=8, help="output lines kept per stream in matrix.json")
    ap.add_argument("--list", action="store_true", help="list the mutations found and exit")
    ap.add_argument("--strict", action="store_true", help="exit 3 when any row is marked")
    a = ap.parse_args(argv)

    repo = a.repo.resolve()
    scorer_root = a.scorer_root.resolve() if a.scorer_root else None
    if not (repo / "unity" / "tools").is_dir():
        ap.error(f"--repo {repo} has no unity/tools folder")
    if scorer_root is not None and not scorer_root.is_dir():
        print(f"note: --scorer-root {scorer_root} does not exist; scorer columns are skipped", file=sys.stderr)
        scorer_root = None

    # Mutation modules read these through conformance_base.repo_root() / scorer_root().
    os.environ["CONFORMANCE_REPO"] = str(repo)
    os.environ["CONFORMANCE_SCORER_ROOT"] = str(scorer_root) if scorer_root else ""
    if str(HERE) not in sys.path:
        sys.path.insert(0, str(HERE))
    import conformance_base  # noqa: PLC0415

    entries, load_errors = discover(HERE)
    only = {name.strip() for chunk in a.only for name in chunk.split(",") if name.strip()}
    if only:
        entries = [(m, e) for m, e in entries if e["family"] in only]
    if a.id:
        entries = [(m, e) for m, e in entries if any(fnmatch.fnmatchcase(e["id"], pattern) for pattern in a.id)]
    if a.list:
        for module, entry in entries:
            print(f"{entry['id']}\t{entry['family']}\t{entry['expect']}\t{module}\t{entry['description']}")
        for problem in load_errors:
            print(f"PROBLEM {problem['module']}: {problem['error']}", file=sys.stderr)
        return 1 if load_errors else 0

    consumers = build_consumers(repo, scorer_root)
    kept = a.dump_dir is not None
    if kept:
        work = a.dump_dir.resolve()
        work.mkdir(parents=True, exist_ok=True)
    else:
        work = Path(tempfile.mkdtemp(prefix="conformance-")).resolve()

    if not entries:
        print("note: no mutations match (check --only / --id, or see the problems listed below)", file=sys.stderr)
    baseline_sha = hashlib.sha256(conformance_base.load_baseline_bytes()).hexdigest()

    def scrub(lines):  # temp folders have random names: keep matrix.json the same from run to run
        return lines if kept else [line.replace(str(work), "<tmp>") for line in lines]

    rows, jobs = [], []
    try:
        for module, entry in entries:
            row = {"id": entry["id"], "family": entry["family"], "module": module,
                   "description": entry["description"], "contract_ref": entry["contract_ref"],
                   "expect": entry["expect"], "status": "ran", "results": {}}
            if entry.get("note"):
                row["note"] = entry["note"]
            rows.append(row)
            try:
                made = entry["make"](conformance_base.load_baseline())
                if made is None:
                    raise conformance_base.Skip("make() returned None")
                data = session_bytes(made)
            except conformance_base.Skip as skip:
                row.update(status="skipped", reason=str(skip) or "skipped by the mutation")
                continue
            except Exception as exc:
                row.update(status="make_error", reason=f"make() raised {type(exc).__name__}: {exc}",
                           traceback=traceback.format_exc(limit=6))
                continue
            folder = work / entry["id"]
            if folder.exists():
                shutil.rmtree(folder)  # a stale dump of the same mutation
            folder.mkdir(parents=True)
            stem, fallback = file_stem(data)
            session = folder / f"{stem}.jsonl"
            session.write_bytes(data)
            write_aux(folder, entry.get("aux", {}))
            row["session"] = {"file_name": session.name, "bytes": len(data), "lines": data.count(b"\n"),
                              "ends_with_newline": data.endswith(b"\n"),
                              "sha256": hashlib.sha256(data).hexdigest()}
            if kept:
                row["session"]["path"] = str(session)
            if fallback:
                row["session"]["file_name_note"] = fallback
            if entry.get("aux"):
                row["session"]["aux_files"] = sorted(entry["aux"])
            if entry.get("args"):
                row["extra_args"] = {cid: list(extra) for cid, extra in entry["args"].items()}
            if (row["session"]["sha256"] == baseline_sha and entry["family"] != "baseline"
                    and not entry.get("aux") and not entry.get("args")):
                row["noop"] = True
            for consumer in consumers:
                if not consumer.available:
                    row["results"][consumer.id] = {"verdict": "skipped", "note": consumer.skip_reason}
                    continue
                extra = substitute(entry.get("args", {}).get(consumer.id, []), session, repo, scorer_root)
                jobs.append((row, consumer, session, extra))

        with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, a.jobs)) as pool:
            futures = {pool.submit(run_consumer, consumer, session, extra, a.timeout, a.head_lines): (row, consumer)
                       for row, consumer, session, extra in jobs}
            for future in concurrent.futures.as_completed(futures):
                row, consumer = futures[future]
                result = future.result()
                result["command"] = shown_command(consumer, result.pop("argv"), result.pop("cwd"), work, kept)
                result["stdout_head"] = scrub(result["stdout_head"])
                result["stderr_head"] = scrub(result["stderr_head"])
                row["results"][consumer.id] = result
    finally:
        if not kept:
            shutil.rmtree(work, ignore_errors=True)

    for row in rows:
        if row["status"] == "ran":
            row["results"] = {c.id: row["results"][c.id] for c in consumers}  # stable column order
            judge(row, consumers)

    rerun = ["python3", str(HERE / "run_matrix.py"), "--repo", str(repo)]
    if scorer_root:
        rerun += ["--scorer-root", str(scorer_root)]
    for family in sorted(only):
        rerun += ["--only", family]
    for pattern in a.id:
        rerun += ["--id", f"'{pattern}'"]
    rerun += ["--out", str(a.out) if a.out else "OUT_DIR", "--dump-dir", str(a.dump_dir) if kept else "DUMP_DIR"]

    ran = [r for r in rows if r["status"] == "ran"]
    matrix = {
        "schema": "conformance-matrix/1",
        "repo": git_info(repo),
        "scorer_root": git_info(scorer_root) if scorer_root else None,
        "python": ".".join(str(part) for part in sys.version_info[:3]),
        "families": sorted({r["family"] for r in rows}),
        "dump_dir": str(work) if kept else None,
        "timeout_s": a.timeout,
        "consumers": [{"id": c.id, "label": c.label, "command": c.shown, "available": c.available,
                       "skip_reason": c.skip_reason} for c in consumers],
        "load_errors": load_errors,
        "totals": {"rows": len(rows), "ran": len(ran),
                   "skipped": sum(1 for r in rows if r["status"] == "skipped"),
                   "make_errors": sum(1 for r in rows if r["status"] == "make_error"),
                   "marked": sum(1 for r in ran if r["marked"]),
                   "split": sum(1 for r in ran if r["consumers_disagree"]),
                   "expect_mismatch": sum(1 for r in ran if r["expect_mismatch"]),
                   "faults": sum(1 for r in ran if r["faults"]),
                   "noop": sum(1 for r in ran if r.get("noop"))},
        "rerun": " ".join(rerun),
        "rows": rows,
    }
    markdown = render_markdown(matrix, consumers)
    if a.out:
        a.out.mkdir(parents=True, exist_ok=True)
        (a.out / "matrix.json").write_text(json.dumps(matrix, indent=1, allow_nan=True) + "\n", encoding="utf-8")
        (a.out / "matrix.md").write_text(markdown, encoding="utf-8")
        totals = matrix["totals"]
        print(f"{totals['rows']} rows: {totals['ran']} ran, {totals['skipped']} skipped, "
              f"{totals['make_errors']} make errors, {totals['marked']} marked "
              f"({totals['split']} split, {totals['expect_mismatch']} against expect, {totals['faults']} with a fault)")
        for c in consumers:
            if not c.available:
                print(f"skipped consumer {c.id}: {c.skip_reason}")
        for row in rows:
            mark = mark_text(row)
            if mark:
                print(f"  {row['id']}: {mark}" + (f" ({row.get('reason')})" if row["status"] != "ran" else ""))
        for problem in load_errors:
            print(f"PROBLEM {problem['module']}: {problem['error']}")
        print(f"wrote {a.out / 'matrix.md'} and {a.out / 'matrix.json'}")
    else:
        sys.stdout.write(markdown)

    if load_errors or any(r["status"] == "make_error" for r in rows):
        return 1
    if a.strict and any(r["marked"] for r in ran):
        return 3
    return 0


if __name__ == "__main__":
    sys.exit(main())
