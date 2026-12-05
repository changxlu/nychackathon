#!/usr/bin/env python3
"""Strict validator for a Contract 2 telemetry session (.jsonl), any task: fls_peg_transfer,
fls_pattern_cut, chole_cvs.

Usage: validate_session.py <file.jsonl> [--ids extra_ids.json] [--task-file task.json]
                           [--manifest manifest.json] [--contracts DIR | --no-contracts]
                           [--allow-incomplete] [--strict-rate] [--strict] [--max-errors N]

Exit 0 if valid, 1 on any violation (each printed with its line number), 2 on usage/IO error.
Unknown tool IDs, structure IDs, event names, task IDs, steps and extra keys are all errors.

Where the allowed IDs come from (data first, built-in lists only as a fallback):
- Structure IDs: --manifest FILE (that case only), else <contracts>/ids.json, else STRUCTURE_IDS below.
- Step names: --task-file for the session's task, else <contracts>/tasks/<task_id>.json, else
  TASK_STEPS below (fls_peg_transfer only). A task with none of these gets a form check only
  (lowercase letters, digits, underscores) and one NOTE line naming the missing task file.
- <contracts> is the repo's /contracts folder unless --contracts DIR says otherwise.
A NOTE is information, not a warning: --strict does not turn it into an error.

Import use:
    from validate_session import validate_file, validate_lines
    v = validate_file("sessions/s_0001.jsonl", manifest="assets/case_001/manifest.json")
    if v.errors: ...   # v.errors and v.warnings are lists of (line_number, message); v.notes is a list of str
"""
import argparse
import json
import math
import re
import statistics
import sys
from pathlib import Path

SCHEMA_VERSION = 1

# The repo's /contracts folder: ids.json (structure IDs) and tasks/<task_id>.json (Contract 3).
DEFAULT_CONTRACTS = Path(__file__).resolve().parents[2] / "contracts"

# Fallback structure IDs for `contact` and <event>:<structure_id>, used only when there is no
# --manifest and no <contracts>/ids.json. Keep equal to contracts/ids.json. Extend with --ids.
STRUCTURE_IDS = {"liver", "gallbladder", "cystic_duct", "cystic_artery", "common_bile_duct",
                 "stomach", "colon", "duodenum", "pancreas", "portal_vein_and_splenic_vein"}

# AGENTS.md 2.3. <contracts>/ids.json may add more under an optional "tools" list.
TOOL_IDS = {"grasper_L", "grasper_R", "scissors", "clip_applier", "hook",
            "liver_retractor", "retrieval_bag", "suction_irrigator", "scope"}
TASK_IDS = {"fls_peg_transfer", "fls_pattern_cut", "chole_cvs"}
MODES = {"practice", "assessed"}

# Box-trainer tasks have no anatomy and no manifest: their header carries case_id "case_000".
BOX_TRAINER_TASKS = {"fls_peg_transfer", "fls_pattern_cut"}
BOX_TRAINER_CASE_ID = "case_000"
CASE_ID_RE = re.compile(r"^case_[0-9]{3,}$")
# Structure IDs and step names: lowercase with underscores (AGENTS.md 2.3, telemetry.schema.json).
# Checked even for IDs listed in --ids / --manifest / --task-file, so a session that passes here
# also passes the JSON schema.
ID_RE = re.compile(r"^[a-z][a-z0-9_]*$")
ID_RULE = "IDs are lowercase letters, digits and underscores, starting with a letter"

# Fallback steps per task, used only when there is no task file (Contract 3) for the task.
# fls_peg_transfer: the same defaults as PegTransferTask.cs.
TASK_STEPS = {"fls_peg_transfer": ["transfer_out", "transfer_back"]}

PLAIN_EVENTS = {"task_start", "task_end", "drop", "overlay_answer", "talk_start", "talk_end"}
STRUCTURE_EVENTS = {"critical_contact", "clip_placed", "cut"}
STEP_EVENT = "step_complete"

HEADER_KEYS = {"schema_version", "session_id", "user_id", "task_id", "case_id", "mode"}
POSE_KEYS = {"t", "tool", "pos", "rot", "jaw", "contact", "force"}

POSE_HZ = 30.0
QUAT_TOL = 0.01
RATE_TOL = 0.20  # allowed relative deviation of median pose interval from 1/30 s
POS_SANITY_M = 5.0  # a coordinate beyond this is almost certainly millimeters, not meters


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


def load_extra_ids(path):
    """Accepts a JSON list of strings, or an object with a list under
    'structures' / 'structure_ids' / 'ids' (items may be strings or {"id": ...})."""
    with open(path, encoding="utf-8") as f:
        data = json.load(f)
    if isinstance(data, dict):
        for key in ("structures", "structure_ids", "ids"):
            if key in data:
                data = data[key]
                break
        else:
            raise ValueError("no 'structures', 'structure_ids' or 'ids' key in ids file")
    if not isinstance(data, list):
        raise ValueError("ids file must be a list or an object holding a list")
    out = set()
    for item in data:
        if isinstance(item, dict):
            item = item.get("id")
        if not isinstance(item, str) or not item:
            raise ValueError(f"bad id entry {item!r}")
        out.add(item)
    return out


def load_contract_ids(path):
    """<contracts>/ids.json -> (set of structure IDs, set of extra tool IDs).
    'structures' is required; 'tools' is optional. Items may be strings or {"id": ...}."""
    with open(path, encoding="utf-8") as f:
        data = json.load(f)
    if not isinstance(data, dict):
        raise ValueError(f"ids file {path} must be a JSON object")
    if data.get("schema_version") != SCHEMA_VERSION or isinstance(data.get("schema_version"), bool):
        raise ValueError(f"ids file {path}: schema_version must be {SCHEMA_VERSION}, got {data.get('schema_version')!r}")
    out = []
    for key, required in (("structures", True), ("tools", False)):
        items = data.get(key, None if required else [])
        if not isinstance(items, list):
            raise ValueError(f"ids file {path}: '{key}' must be a list of IDs")
        ids = set()
        for item in items:
            if isinstance(item, dict):
                item = item.get("id")
            if not isinstance(item, str) or not item:
                raise ValueError(f"ids file {path}: bad entry {item!r} in '{key}'")
            ids.add(item)
        out.append(ids)
    return out[0], out[1]


def load_manifest(path):
    """Contract 1 asset manifest -> (case_id, set of structure IDs)."""
    with open(path, encoding="utf-8") as f:
        data = json.load(f)
    if not isinstance(data, dict):
        raise ValueError(f"manifest {path} must be a JSON object")
    if data.get("schema_version") != SCHEMA_VERSION or isinstance(data.get("schema_version"), bool):
        raise ValueError(f"manifest {path}: schema_version must be {SCHEMA_VERSION}, got {data.get('schema_version')!r}")
    case_id = data.get("case_id")
    if not isinstance(case_id, str) or not case_id:
        raise ValueError(f"manifest {path}: 'case_id' must be a non-empty string")
    structures = data.get("structures")
    if not isinstance(structures, list):
        raise ValueError(f"manifest {path}: 'structures' must be a list")
    ids = set()
    for item in structures:
        sid = item.get("id") if isinstance(item, dict) else None
        if not isinstance(sid, str) or not sid:
            raise ValueError(f"manifest {path}: every structure needs a string 'id', got {item!r}")
        ids.add(sid)
    return case_id, ids


def load_task_file(path):
    """Contract 3 task definition -> (task_id, list of step names)."""
    with open(path, encoding="utf-8") as f:
        data = json.load(f)
    if not isinstance(data, dict):
        raise ValueError(f"task file {path} must be a JSON object")
    if data.get("schema_version") != SCHEMA_VERSION or isinstance(data.get("schema_version"), bool):
        raise ValueError(f"task file {path}: schema_version must be {SCHEMA_VERSION}, got {data.get('schema_version')!r}")
    task_id, steps = data.get("task_id"), data.get("steps")
    if not isinstance(task_id, str) or task_id not in TASK_IDS:
        raise ValueError(f"task file {path}: unknown task_id {task_id!r} (allowed: {sorted(TASK_IDS)})")
    if not isinstance(steps, list) or not all(isinstance(s, str) and s for s in steps):
        raise ValueError(f"task file {path}: 'steps' must be a list of step names")
    return task_id, list(steps)


class Validator:
    def __init__(self, structure_ids, task_steps, allow_incomplete=False, strict_rate=False,
                 strict=False, manifest_case_id=None, tool_ids=None, contracts_dir=None, notes=()):
        self.structure_ids = structure_ids
        self.task_steps = task_steps  # task_id -> steps, from --task-file only
        self.tool_ids = set(TOOL_IDS) if tool_ids is None else set(tool_ids)
        self.contracts_dir = contracts_dir  # Path, or None = do not look for task files
        self.allow_incomplete = allow_incomplete
        self.strict_rate = strict_rate
        self.strict = strict  # every warning becomes an error
        self.manifest_case_id = manifest_case_id
        self.steps = None         # step list of the session's task; None = check the form only
        self.steps_source = None  # where self.steps came from, for messages
        self.notes = list(notes)  # information lines; never errors, not even with --strict
        self.errors = []
        self.warnings = []
        self.counts = {"pose": 0, "event": 0}
        self.events = {}      # event string -> count, in order of first appearance
        self.header = None
        self.duration = None
        self._warned = set()

    def err(self, ln, msg):
        self.errors.append((ln, msg))

    def warn(self, ln, msg, once=None):
        if once is not None:
            if once in self._warned:
                return
            self._warned.add(once)
        (self.errors if self.strict else self.warnings).append((ln, msg))

    def resolve_steps(self, task_id):
        """Find the step list of the session's task. Order: --task-file, <contracts>/tasks/<task_id>.json,
        the built-in fallback. With none of them, step names get a form check only and one NOTE.
        Raises ValueError if the contracts task file exists but cannot be used."""
        if task_id not in TASK_IDS:
            return
        if task_id in self.task_steps:
            self.steps, self.steps_source = self.task_steps[task_id], "--task-file"
            return
        path = None
        if self.contracts_dir is not None:
            path = Path(self.contracts_dir) / "tasks" / f"{task_id}.json"
            if path.is_file():
                file_task, steps = load_task_file(path)
                if file_task != task_id:
                    raise ValueError(f"task file {path}: task_id is {file_task!r}, expected {task_id!r}")
                self.steps, self.steps_source = steps, str(path)
                return
        where = f"no task file {path}" if path is not None else f"no task file for {task_id!r} (contracts folder not read)"
        if task_id in TASK_STEPS:
            self.steps, self.steps_source = TASK_STEPS[task_id], "built-in"
            self.notes.append(f"{where}: step names checked against the built-in list {TASK_STEPS[task_id]}")
        else:
            self.notes.append(f"{where}: step names of {task_id!r} checked for form only "
                              f"(lowercase letters, digits, underscores); pass --task-file to check them")

    # ---- header -------------------------------------------------------
    def check_header(self, ln, o):
        keys = set(o)
        for k in sorted(HEADER_KEYS - keys):
            self.err(ln, f"header missing key '{k}'")
        for k in sorted(keys - HEADER_KEYS):
            self.err(ln, f"header has unknown key '{k}'")
        if "schema_version" in o and (o["schema_version"] != SCHEMA_VERSION or isinstance(o["schema_version"], bool)
                                      or not isinstance(o["schema_version"], int)):
            self.err(ln, f"schema_version must be integer {SCHEMA_VERSION}, got {o['schema_version']!r}")
        for k in ("session_id", "user_id"):
            if k in o and (not isinstance(o[k], str) or not o[k]):
                self.err(ln, f"header '{k}' must be a non-empty string, got {o[k]!r}")
        task_id = o.get("task_id") if isinstance(o.get("task_id"), str) else None
        if "task_id" in o and task_id not in TASK_IDS:
            self.err(ln, f"unknown task_id {o['task_id']!r} (allowed: {sorted(TASK_IDS)})")
        if "case_id" in o:
            c = o["case_id"]
            if not isinstance(c, str) or not CASE_ID_RE.match(c):
                self.err(ln, f"header 'case_id' must be a string like 'case_001' "
                             f"(box-trainer tasks use '{BOX_TRAINER_CASE_ID}', never null), got {c!r}")
            elif task_id in BOX_TRAINER_TASKS and c != BOX_TRAINER_CASE_ID:
                self.err(ln, f"task {task_id!r} is a box-trainer task: case_id must be "
                             f"'{BOX_TRAINER_CASE_ID}', got {c!r}")
            elif task_id in TASK_IDS and task_id not in BOX_TRAINER_TASKS and c == BOX_TRAINER_CASE_ID:
                self.err(ln, f"case_id '{BOX_TRAINER_CASE_ID}' is the box trainer (no anatomy); "
                             f"task {task_id!r} needs a real case")
            elif self.manifest_case_id is not None and c != self.manifest_case_id:
                self.err(ln, f"case_id {c!r} does not match the manifest's case_id {self.manifest_case_id!r}")
        if "mode" in o and (not isinstance(o["mode"], str) or o["mode"] not in MODES):
            self.err(ln, f"mode must be one of {sorted(MODES)}, got {o['mode']!r}")
        self.header = o
        self.resolve_steps(task_id)
        return task_id

    # ---- pose ---------------------------------------------------------
    def check_pose(self, ln, o):
        keys = set(o)
        for k in sorted(POSE_KEYS - keys):
            self.err(ln, f"pose line missing key '{k}'")
        for k in sorted(keys - POSE_KEYS):
            self.err(ln, f"pose line has unknown key '{k}'")
        if "tool" in o and (not isinstance(o["tool"], str) or o["tool"] not in self.tool_ids):
            self.err(ln, f"unknown tool {o['tool']!r} (allowed: {sorted(self.tool_ids)})")
        if "pos" in o:
            p = o["pos"]
            if not (isinstance(p, list) and len(p) == 3 and all(is_num(x) for x in p)):
                self.err(ln, f"pos must be 3 finite numbers (meters), got {p!r}")
            elif any(abs(x) > POS_SANITY_M for x in p):
                self.warn(ln, f"pos {p!r} is more than {POS_SANITY_M:g} m from the origin; positions are meters "
                              "(is this millimeters?)", once=f"pos:{o.get('tool')!r}")
        if "rot" in o:
            r = o["rot"]
            if not (isinstance(r, list) and len(r) == 4 and all(is_num(x) for x in r)):
                self.err(ln, f"rot must be quaternion [x,y,z,w] of 4 finite numbers, got {r!r}")
            else:
                n = math.sqrt(sum(x * x for x in r))
                if abs(n - 1.0) > QUAT_TOL:
                    self.err(ln, f"rot is not unit length (norm {n:.4f})")
        if "jaw" in o and not (is_num(o["jaw"]) and 0.0 <= o["jaw"] <= 1.0):
            self.err(ln, f"jaw must be a number in [0,1] (0 closed, 1 open), got {o['jaw']!r}")
        if "contact" in o and o["contact"] is not None:
            c = o["contact"]
            if not isinstance(c, str) or c not in self.structure_ids:
                self.err(ln, f"unknown contact structure ID {c!r} (allowed: {sorted(self.structure_ids)} or null)")
            elif not ID_RE.match(c):
                self.err(ln, f"malformed contact structure ID {c!r}: {ID_RULE}")
        if "force" in o and o["force"] is not None:
            if not (is_num(o["force"]) and o["force"] >= 0):
                self.err(ln, f"force must be null or a non-negative number (newtons), got {o['force']!r}")

    # ---- event --------------------------------------------------------
    def check_event(self, ln, o, task_id):
        """Returns the base event name if recognisable, else None."""
        ev = o.get("event")
        allowed = {"t", "event", "tool"}
        if not isinstance(ev, str) or not ev:
            self.err(ln, f"event must be a non-empty string, got {ev!r}")
            return None
        base, sep, arg = ev.partition(":")
        if base in PLAIN_EVENTS:
            if sep:
                self.err(ln, f"event '{base}' takes no ':<arg>', got {ev!r}")
        elif base in STRUCTURE_EVENTS:
            if not arg:
                self.err(ln, f"event '{base}' needs ':<structure_id>', got {ev!r}")
            elif arg not in self.structure_ids:
                self.err(ln, f"unknown structure ID {arg!r} in event {ev!r} (allowed: {sorted(self.structure_ids)})")
            elif not ID_RE.match(arg):
                self.err(ln, f"malformed structure ID {arg!r} in event {ev!r}: {ID_RULE}")
        elif base == STEP_EVENT:
            steps = self.steps  # None: no task file for this task, the form is all that can be checked
            if not arg:
                self.err(ln, f"event 'step_complete' needs ':<step>', got {ev!r}")
            elif steps is not None and arg not in steps:
                self.err(ln, f"unknown step {arg!r} for task {task_id!r} (allowed: {steps})")
            elif not ID_RE.match(arg):
                self.err(ln, f"malformed step name {arg!r} in event {ev!r}: {ID_RULE}")
        else:
            self.err(ln, f"unknown event {ev!r} (closed list, no free text)")
            return None

        if base == "overlay_answer":
            allowed |= {"id", "choice"}
            if not isinstance(o.get("id"), str) or not o.get("id"):
                self.err(ln, f"overlay_answer needs string 'id', got {o.get('id')!r}")
            ch = o.get("choice")
            if not isinstance(ch, int) or isinstance(ch, bool) or ch < 0:
                self.err(ln, f"overlay_answer needs integer 'choice' >= 0, got {ch!r}")
            if isinstance(self.header, dict) and self.header.get("mode") == "assessed":
                self.warn(ln, "overlay_answer in an 'assessed' session (Contract 4: no quiz cards in assessed mode)")
        for k in sorted(set(o) - allowed):
            self.err(ln, f"event line has unknown key '{k}'")
        if "tool" in o and (not isinstance(o["tool"], str) or o["tool"] not in self.tool_ids):
            self.err(ln, f"unknown tool {o['tool']!r} (allowed: {sorted(self.tool_ids)})")
        return base

    # ---- whole file ---------------------------------------------------
    def run(self, path):
        with open(path, "rb") as f:
            raw = f.read()
        self.run_bytes(raw)

    def run_bytes(self, raw):
        """Validate the whole content of a session file (bytes)."""
        if not raw:
            self.err(1, "file is empty (no header)")
            return
        if raw.startswith(b"\xef\xbb\xbf"):
            self.err(1, "file starts with a UTF-8 BOM")
            raw = raw[3:]
        if not raw.endswith(b"\n"):
            self.warn(raw.count(b"\n") + 1, "last line has no trailing newline (truncated write?)")
        lines = raw.split(b"\n")
        if lines and lines[-1] == b"":
            lines.pop()

        task_id = None
        last_t = None
        seen_start = False
        end_ln = None
        talking = False
        steps_done = []
        pose_times = {}
        early_poses = []  # line numbers of pose lines before task_start

        for ln, bline in enumerate(lines, 1):
            if bline.endswith(b"\r"):
                bline = bline[:-1]
            try:
                text = bline.decode("utf-8")
            except UnicodeDecodeError as e:
                self.err(ln, f"not valid UTF-8: {e}")
                continue
            if not text.strip():
                self.err(ln, "blank line")
                continue
            try:
                o = parse_line(text)
            except (ValueError, RecursionError) as e:
                self.err(ln, f"invalid JSON: {e}")
                continue
            if not isinstance(o, dict):
                self.err(ln, "line is not a JSON object")
                continue

            if ln == 1:
                if "schema_version" not in o and ("t" in o or "event" in o or "tool" in o):
                    self.err(ln, "first line must be the session header")
                else:
                    task_id = self.check_header(ln, o)
                    continue
            elif "schema_version" in o or "session_id" in o:
                self.err(ln, "header line may only appear as line 1")
                continue

            # time
            t = o.get("t")
            t_ok = False
            if "t" not in o:
                self.err(ln, "missing 't'")
            elif not is_num(t):
                self.err(ln, f"'t' must be a finite number, got {t!r}")
            elif t < 0:
                self.err(ln, f"'t' is negative ({t}); t is seconds since task_start")
            else:
                t_ok = True
                if last_t is not None and t < last_t:
                    self.err(ln, f"'t' decreased: {t} after {last_t}")
                last_t = t if last_t is None else max(last_t, t)

            if end_ln is not None:
                self.err(ln, f"line after task_end (task_end was line {end_ln})")

            if "event" in o:
                self.counts["event"] += 1
                if "pos" in o or "rot" in o:
                    self.err(ln, "line has both 'event' and pose fields")
                base = self.check_event(ln, o, task_id)
                if base is not None:
                    self.events[o["event"]] = self.events.get(o["event"], 0) + 1
                if base == "task_start":
                    if seen_start:
                        self.err(ln, "duplicate task_start")
                    seen_start = True
                    if t_ok and t != 0:
                        self.err(ln, f"task_start must be at t=0, got t={t}")
                elif base is not None and not seen_start:
                    self.err(ln, f"event '{o['event']}' before task_start")
                if base == "task_end":
                    if end_ln is None:
                        end_ln = ln
                elif base == "talk_start":
                    if talking:
                        self.err(ln, "talk_start while already talking (no talk_end)")
                    talking = True
                elif base == "talk_end":
                    if not talking:
                        self.err(ln, "talk_end without talk_start")
                    talking = False
                elif base == STEP_EVENT:
                    step = o["event"].partition(":")[2]
                    if step in steps_done:
                        self.err(ln, f"step {step!r} completed twice")
                    steps_done.append(step)
            elif "tool" in o or "pos" in o:
                self.counts["pose"] += 1
                self.check_pose(ln, o)
                if not seen_start:
                    early_poses.append(ln)
                if t_ok and isinstance(o.get("tool"), str):
                    pose_times.setdefault(o["tool"], []).append((ln, t))
            else:
                self.err(ln, "line is neither a pose line (tool/pos) nor an event line (event)")

        n = len(lines)
        if early_poses:
            self.err(early_poses[0], f"{len(early_poses)} pose line(s) before task_start; pose lines exist only "
                                     "between task_start and task_end")
        if not seen_start:
            self.err(n, "no task_start event in session")
        if end_ln is None:
            (self.warn if self.allow_incomplete else self.err)(n, "no task_end event (use --allow-incomplete for a live/crashed session)")
        if talking:
            (self.warn if self.allow_incomplete else self.err)(n, "talk_start never closed by talk_end")

        for tool, pts in sorted(pose_times.items()):
            dts = [b[1] - a[1] for a, b in zip(pts, pts[1:])]
            if not dts:
                continue
            for (a_ln, a_t), (b_ln, b_t) in zip(pts, pts[1:]):
                if b_t == a_t:
                    self.err(b_ln, f"duplicate pose for {tool} at t={b_t} (also line {a_ln})")
            med = statistics.median(dts)
            if med <= 0 or abs(med - 1 / POSE_HZ) > RATE_TOL / POSE_HZ:
                rate = f"{1 / med:.1f} Hz" if med > 0 else "n/a"
                msg = f"{tool} pose rate is {rate} (median dt {med:.4f}s), expected {POSE_HZ:.0f} Hz"
                (self.err if self.strict_rate else self.warn)(pts[0][0], msg)
        self.duration = last_t
        self.errors.sort(key=lambda e: e[0])    # by line number; stable
        self.warnings.sort(key=lambda w: w[0])


def make_validator(ids=None, task_files=(), manifest=None, allow_incomplete=False, strict_rate=False, strict=False,
                   contracts=None):
    """Build a Validator. `ids`: extra structure IDs (set) or a path to an --ids file.
    `task_files`: Contract 3 task files; they win over <contracts>/tasks. `manifest`: Contract 1
    manifest; when given, structure IDs must be in it (ids.json and the built-in list are not
    used) and the header case_id must match. `contracts`: the folder holding ids.json and
    tasks/<task_id>.json; None = the repo's /contracts, False = read no contracts folder."""
    extra = set()
    if ids:
        extra = set(ids) if not isinstance(ids, (str, bytes)) and not hasattr(ids, "__fspath__") else load_extra_ids(ids)
    if contracts is False:
        contracts_dir = None
    else:
        contracts_dir = Path(contracts) if contracts is not None else DEFAULT_CONTRACTS
    notes = []
    tools = set(TOOL_IDS)
    ids_file = contracts_dir / "ids.json" if contracts_dir is not None else None
    contract_structures = None
    if ids_file is not None and ids_file.is_file():
        contract_structures, extra_tools = load_contract_ids(ids_file)
        tools |= extra_tools
    manifest_case_id = None
    if manifest:
        manifest_case_id, allowed = load_manifest(manifest)
    elif contract_structures is not None:
        allowed = contract_structures
    else:
        allowed = set(STRUCTURE_IDS)
        where = f"no {ids_file}" if ids_file is not None else "contracts folder not read"
        notes.append(f"{where}: structure IDs checked against the built-in list {sorted(STRUCTURE_IDS)}")
    steps = {}
    for tf in task_files:
        task_id, task_steps = load_task_file(tf)
        steps[task_id] = task_steps
    return Validator(allowed | extra, steps, allow_incomplete, strict_rate, strict=strict,
                     manifest_case_id=manifest_case_id, tool_ids=tools, contracts_dir=contracts_dir, notes=notes)


def validate_file(path, **options):
    """Validate a session file; returns the Validator (see .errors, .warnings, .notes, .counts,
    .events, .duration). Options as for make_validator. Raises OSError/ValueError if a file
    (session, manifest, ids or task file) cannot be loaded."""
    v = make_validator(**options)
    v.run(path)
    return v


def validate_lines(lines, **options):
    """Same as validate_file for an iterable of lines (str or bytes, without line ends)."""
    v = make_validator(**options)
    data = [ln.encode("utf-8") if isinstance(ln, str) else bytes(ln) for ln in lines]
    v.run_bytes(b"".join(ln + b"\n" for ln in data))
    return v


def main(argv=None):
    ap = argparse.ArgumentParser(description="Strict Contract 2 telemetry validator.")
    ap.add_argument("file")
    ap.add_argument("--ids", help="JSON file with extra allowed structure IDs")
    ap.add_argument("--task-file", action="append", default=[],
                    help="Contract 3 task JSON to take step names from (repeatable)")
    ap.add_argument("--manifest", help="Contract 1 manifest (assets/<case_id>/manifest.json): structure IDs must be "
                                       "in it and the header case_id must match")
    ap.add_argument("--contracts", help="folder with ids.json and tasks/<task_id>.json "
                                        f"(default: {DEFAULT_CONTRACTS})")
    ap.add_argument("--no-contracts", action="store_true", help="read no contracts folder: built-in ID and step lists only")
    ap.add_argument("--allow-incomplete", action="store_true", help="missing task_end is a warning")
    ap.add_argument("--strict-rate", action="store_true", help="pose rate off 30 Hz is an error, not a warning")
    ap.add_argument("--strict", action="store_true", help="every warning is an error")
    ap.add_argument("--max-errors", type=int, default=50, help="max errors to print (0 = all)")
    a = ap.parse_args(argv)
    if a.no_contracts and a.contracts:
        ap.error("--contracts and --no-contracts exclude each other")

    try:
        v = validate_file(a.file, ids=a.ids, task_files=a.task_file, manifest=a.manifest,
                          allow_incomplete=a.allow_incomplete, strict_rate=a.strict_rate, strict=a.strict,
                          contracts=False if a.no_contracts else a.contracts)
    except (OSError, ValueError, KeyError, TypeError) as e:
        print(f"ERROR: {type(e).__name__}: {e}", file=sys.stderr)
        return 2

    for msg in v.notes:
        print(f"NOTE: {msg}")
    for ln, msg in v.warnings:
        print(f"{a.file}:{ln}: warning: {msg}")
    shown = v.errors if a.max_errors <= 0 else v.errors[:a.max_errors]
    for ln, msg in shown:
        print(f"{a.file}:{ln}: error: {msg}")
    if len(shown) < len(v.errors):
        print(f"... {len(v.errors) - len(shown)} more errors not shown (--max-errors 0 for all)")
    if v.errors:
        print(f"FAIL: {len(v.errors)} error(s), {len(v.warnings)} warning(s) in {a.file}")
        return 1
    print(f"OK: {a.file}: {v.counts['pose']} pose lines, {v.counts['event']} events, "
          f"last t={v.duration}, {len(v.warnings)} warning(s)")
    print("    events: " + (", ".join(f"{name} x{n}" for name, n in v.events.items()) or "none"))
    return 0


if __name__ == "__main__":
    sys.exit(main())
