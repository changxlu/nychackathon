"""Deterministic scorer: session .jsonl + task file -> score output.

In:  Contract 2 telemetry and a Contract 3 task file (AGENTS.md section 3).
Out: the "Score output" object from AGENTS.md section 3.

Rules this file enforces (AGENTS.md 2.6 and section 4):
- Every number is computed here from telemetry. Nothing else writes numbers.
- A target or max without a source is ignored: the raw metric is shown with
  no pass line.
- Same session file + same task file -> same output. No clocks, no randomness.
- Unknown tool, structure, step or event IDs stop the run with an error.
- `force` may be null and is never required.
- `t` is seconds since task_start; the first pose line need not be at t=0.

Stdlib only.
"""
from __future__ import annotations

import argparse
import json
import math
import re
import sys
from pathlib import Path

SCHEMA_VERSION = 1
REPO = Path(__file__).resolve().parents[2]

# Closed vocabularies from AGENTS.md 2.3. contracts/ids.json may extend the
# tool and structure lists once it exists.
TOOL_IDS = frozenset({"grasper_L", "grasper_R", "scissors", "clip_applier", "hook"})
MODES = ("practice", "assessed")
PLAIN_EVENTS = frozenset({"task_start", "task_end", "drop", "overlay_answer", "talk_start", "talk_end"})
STRUCTURE_EVENTS = frozenset({"critical_contact", "clip_placed", "cut"})
STEP_EVENT = "step_complete"
OVERLAY_KINDS = frozenset({"quiz", "hint", "label", "caption"})
CASE_ID = re.compile(r"case_[0-9]{3,}")
# B's convention (unity/tools/README.md): box-trainer tasks have no anatomy and
# carry this case ID, which has no manifest. `null` is not a valid case ID.
NO_ANATOMY_CASE = "case_000"
PLAIN_ID = re.compile(r"[a-z0-9_]{1,64}")  # task IDs and step names (AGENTS.md 2.3)

# metric id -> (label, unit, decimals shown). All are lower-is-better.
METRICS = {
    "time_s": ("Time", " s", 2),
    "drops": ("Drops", "", 0),
    "path_m": ("Path length", " m", 3),
    "critical_contacts": ("Critical contacts", "", 0),
}


class ScoringError(ValueError):
    """The session, task file or overlay log breaks a contract."""


# --------------------------------------------------------------------------
# Inputs
# --------------------------------------------------------------------------

def load_task(path: Path) -> dict:
    if not Path(path).is_file():
        raise ScoringError(f"no task file at {path}. Each task needs contracts/tasks/<task_id>.json (Contract 3).")
    task = _read_json(path, "task file")
    if not isinstance(task, dict):
        raise ScoringError(f"task file {path}: expected a JSON object")
    for key in ("schema_version", "task_id", "steps", "metrics"):
        if key not in task:
            raise ScoringError(f"task file {path}: missing '{key}'")
    if not _is_version(task["schema_version"]):
        raise ScoringError(f"task file {path}: schema_version {task['schema_version']!r}, expected {SCHEMA_VERSION}")
    if not (isinstance(task["steps"], list) and all(isinstance(step, str) for step in task["steps"])):
        raise ScoringError(f"task file {path}: 'steps' must be a list of step names")
    if not isinstance(task["metrics"], dict):
        raise ScoringError(f"task file {path}: 'metrics' must be an object")
    for name, spec in task["metrics"].items():
        if name not in METRICS:
            raise ScoringError(f"task file {path}: unknown metric '{name}'. Known: {sorted(METRICS)}")
        if not isinstance(spec, dict):
            raise ScoringError(f"task file {path}: metric '{name}' must be an object, got {spec!r}")
        for limit in ("target", "max"):
            if limit in spec and not _is_number(spec[limit]):
                raise ScoringError(f"task file {path}: {name}.{limit} must be a number")
        if "source" in spec and not isinstance(spec["source"], str):
            raise ScoringError(f"task file {path}: {name}.source must be text naming the published source")
    return task


RULE_KINDS = ("step_before_events", "events_only_on")


def load_rubric(path, task=None) -> dict:
    """A task's rubric: sourced rules beyond the numeric limits, plus coaching
    tips. Rubrics are C's data (edu/data/rubrics/<task_id>.json), so a program
    can adjust one without touching the Contract 3 task file. No file: no rules.

    A rubric that is present but wrong stops the run instead of silently not
    applying (AGENTS.md 4.9). With `task` given, the rubric must name that task
    and its rule steps must be steps of that task.
    """
    path = Path(path)
    if not path.exists():
        return {"rules": [], "coaching": {}}
    if not path.is_file():
        raise ScoringError(f"rubric {path}: not a file")
    rubric = _read_json(path, "rubric")
    if not isinstance(rubric, dict) or not _is_version(rubric.get("schema_version")):
        raise ScoringError(f"rubric {path}: expected an object with schema_version {SCHEMA_VERSION}")
    if task is not None and rubric.get("task_id") != task.get("task_id"):
        raise ScoringError(f"rubric {path}: is for task {rubric.get('task_id')!r}, not {task.get('task_id')!r}")
    rules = rubric.get("rules", [])
    if not isinstance(rules, list):
        raise ScoringError(f"rubric {path}: 'rules' must be a list")
    seen = set()
    for rule in rules:
        if not isinstance(rule, dict) or not isinstance(rule.get("id"), str) or rule.get("kind") not in RULE_KINDS:
            raise ScoringError(f"rubric {path}: each rule needs a text 'id' and a 'kind' in {RULE_KINDS}")
        if rule["id"] in seen:
            raise ScoringError(f"rubric {path}: rule ID {rule['id']!r} is used twice")
        seen.add(rule["id"])
        events = rule.get("events")
        if not isinstance(rule.get("text"), str) or not isinstance(events, list) or not events:
            raise ScoringError(f"rubric {path}: rule {rule['id']} needs 'text' and a list of 'events'")
        unknown = [e for e in events if not isinstance(e, str) or e not in STRUCTURE_EVENTS]
        if unknown:
            raise ScoringError(f"rubric {path}: rule {rule['id']} names events {unknown!r}; "
                               f"expected names from {sorted(STRUCTURE_EVENTS)}")
        if rule["kind"] == "step_before_events":
            if not isinstance(rule.get("step"), str):
                raise ScoringError(f"rubric {path}: rule {rule['id']} needs a 'step'")
            if task is not None and rule["step"] not in task.get("steps", []):
                raise ScoringError(f"rubric {path}: rule {rule['id']} names step {rule['step']!r}, "
                                   f"which is not a step of {task.get('task_id')}")
        if rule["kind"] == "events_only_on":
            structures = rule.get("structures")
            if (not isinstance(structures, list) or not structures
                    or not all(isinstance(sid, str) and PLAIN_ID.fullmatch(sid) for sid in structures)):
                raise ScoringError(f"rubric {path}: rule {rule['id']} needs 'structures', a list of structure IDs")
    if not isinstance(rubric.get("coaching", {}), dict):
        raise ScoringError(f"rubric {path}: 'coaching' must be an object")
    return {"rules": rules, "coaching": rubric.get("coaching", {})}


def rule_results(rubric: dict, events: list) -> list:
    """Judge each sourced rubric rule against the events inside the task window.

    `events` is a list of (t, name, arg). Returns one dict per rule with
    `broken` True, False, or None when the rule names no source and is skipped.
    """
    results = []
    for rule in rubric.get("rules", []):
        result = {"id": rule["id"], "text": rule["text"], "source": rule.get("source"), "broken": None, "at": None,
                  "tested": False}
        if not _has_source(rule):
            results.append(result)
            continue
        watched = [(t, name, arg) for t, name, arg in events if name in rule["events"]]
        if rule["kind"] == "step_before_events":
            done = [t for t, name, arg in events if name == STEP_EVENT and arg == rule["step"]]
            early = [t for t, _, _ in watched if not done or t < done[0]]
        else:
            early = [t for t, _, arg in watched if arg not in rule["structures"]]
        result["broken"] = bool(early)
        result["tested"] = bool(watched)
        result["at"] = min(early) if early else None
        results.append(result)
    return results


def load_known_ids(case_id, assets_dir: Path, contracts_dir: Path):
    """Return (structure_ids, tool_ids) valid for a session on this case.

    A structure is valid only if the session's own case manifest lists it.
    contracts/ids.json is the team's register of ID names, not a list of what
    a given case contains, so it never widens the set: a `cystic_duct` contact
    in a case without one is a telemetry error. It may add tool IDs.
    """
    structures, tools = set(), set(TOOL_IDS)
    ids_file = Path(contracts_dir) / "ids.json"
    if ids_file.is_file():
        data = _read_json(ids_file, "ID list")
        if isinstance(data, dict):
            tools.update(_id_list(data.get("tools", [])))
    if not (isinstance(case_id, str) and CASE_ID.fullmatch(case_id)):
        raise ScoringError(f"session header: case_id {case_id!r} is not a case ID such as 'case_001' "
                           f"(tasks without anatomy use '{NO_ANATOMY_CASE}')")
    if case_id != NO_ANATOMY_CASE:
        # A session that names a case must name a real one (AGENTS.md 4.9).
        manifest = Path(assets_dir) / case_id / "manifest.json"
        if not manifest.is_file():
            raise ScoringError(f"session header: no manifest for case {case_id!r} at {manifest}")
        data = _read_json(manifest, "case manifest")
        if not (isinstance(data, dict) and isinstance(data.get("structures"), list)):
            raise ScoringError(f"case manifest {manifest}: expected an object with a 'structures' list")
        structures.update(_id_list(data["structures"], f"case manifest {manifest}"))
    return structures, tools


def load_overlay_log(path: Path):
    """C's own record of the overlay commands it sent during one session.

    First line: `{"schema_version":1,"session_id":"<id>"}`, naming the session
    the log belongs to. Then the Contract 4 `overlay_show` lines as sent, each
    with a private `t` (seconds since task_start) and, on quiz lines, a private
    `answer` (index of the correct option). B never sees the private fields.

    Returns (session_id or None, list of overlay_show commands).
    """
    shown, session_id = [], None
    for lineno, line in enumerate(_read_text(path, "overlay log").splitlines(), 1):
        if not line.strip():
            continue
        try:
            obj = json.loads(line)
        except json.JSONDecodeError as err:
            raise ScoringError(f"overlay log {path}:{lineno}: not valid JSON ({err.msg})") from None
        if not isinstance(obj, dict):
            raise ScoringError(f"overlay log {path}:{lineno}: expected a JSON object")
        if "cmd" not in obj and "session_id" in obj:
            if session_id is not None:
                raise ScoringError(f"overlay log {path}:{lineno}: a second session line")
            if not _is_version(obj.get("schema_version")) or not isinstance(obj["session_id"], str):
                raise ScoringError(f"overlay log {path}:{lineno}: session line needs schema_version {SCHEMA_VERSION} and a text session_id")
            session_id = obj["session_id"]
            continue
        if obj.get("cmd") != "overlay_show":
            continue
        if "t" in obj and not _is_number(obj["t"]):
            raise ScoringError(f"overlay log {path}:{lineno}: 't' must be a number")
        if obj.get("kind") not in OVERLAY_KINDS:
            raise ScoringError(f"overlay log {path}:{lineno}: unknown kind {obj.get('kind')!r}")
        if not isinstance(obj.get("id"), str):
            raise ScoringError(f"overlay log {path}:{lineno}: overlay_show needs a string 'id'")
        if obj["kind"] == "quiz" and not _is_int(obj.get("answer")):
            raise ScoringError(f"overlay log {path}:{lineno}: quiz {obj['id']} has no integer 'answer'")
        shown.append(obj)
    return session_id, shown


def _read_text(path, what: str) -> str:
    try:
        return Path(path).read_text(encoding="utf-8")
    except (OSError, UnicodeDecodeError) as err:
        raise ScoringError(f"{what} {path}: cannot be read as UTF-8 text ({err})") from None


def _read_json(path, what: str):
    try:
        return json.loads(_read_text(path, what))
    except json.JSONDecodeError as err:
        raise ScoringError(f"{what} {path}: not valid JSON ({err.msg}, line {err.lineno})") from None


def _id_list(items, what: str = "ID list") -> list:
    if not isinstance(items, list):
        raise ScoringError(f"{what}: expected a list of IDs, got {items!r}")
    ids = []
    for item in items:
        if isinstance(item, dict) and isinstance(item.get("id"), str):
            ids.append(item["id"])
        elif isinstance(item, str):
            ids.append(item)
        else:
            raise ScoringError(f"{what}: every entry needs a string ID, got {item!r}")
    return ids


def _has_source(spec: dict) -> bool:
    """AGENTS.md 2.6: a limit counts only if it names its published source."""
    source = spec.get("source")
    return isinstance(source, str) and bool(source.strip())


def _is_int(value) -> bool:
    return type(value) is int


def _is_version(value) -> bool:
    return _is_int(value) and value == SCHEMA_VERSION


def _fmt(value, decimals: int) -> str:
    """The number exactly as it appears in `metrics`, with no re-rounding."""
    if not decimals:
        return str(int(value))
    return f"{value:.{decimals}f}".rstrip("0").rstrip(".")


def _is_number(value) -> bool:
    return isinstance(value, (int, float)) and not isinstance(value, bool) and math.isfinite(value)


# --------------------------------------------------------------------------
# Scoring
# --------------------------------------------------------------------------

class SessionScorer:
    """Feed it telemetry lines in order, then call result().

    Works the same on a recorded file and on lines arriving over the
    WebSocket, so the live path and the replay path cannot disagree.
    """

    def __init__(self, task: dict, structure_ids=(), tool_ids=TOOL_IDS, rubric=None):
        self.task = task
        self.rubric = rubric or {"rules": [], "coaching": {}}
        self.steps = list(task["steps"])
        self.structure_ids = set(structure_ids)
        self.tool_ids = set(tool_ids)
        self.header = None
        self.samples = {}        # tool -> [(t, x, y, z)]
        self.events = []         # (t, name, arg, raw)
        self.t_start = None
        self.t_end = None
        self.t_last = None
        self.flags = []

    # -- input ------------------------------------------------------------

    def feed(self, obj: dict, where: str = "line") -> None:
        if not isinstance(obj, dict):
            raise ScoringError(f"{where}: expected a JSON object")
        if self.header is None:
            self._read_header(obj, where)
        elif "event" in obj and "pos" in obj:
            raise ScoringError(f"{where}: a line cannot be both an event and a pose")
        elif "event" in obj:
            self._read_event(obj, where)
        elif "tool" in obj and "pos" in obj:
            self._read_pose(obj, where)
        else:
            raise ScoringError(f"{where}: neither a pose line nor an event line")

    def _read_header(self, obj, where):
        for key in ("schema_version", "session_id", "user_id", "task_id", "case_id", "mode"):
            if key not in obj:
                raise ScoringError(f"{where}: session header is missing '{key}'")
        if not _is_version(obj["schema_version"]):
            raise ScoringError(f"{where}: schema_version {obj['schema_version']!r}, expected {SCHEMA_VERSION}")
        if obj["mode"] not in MODES:
            raise ScoringError(f"{where}: mode {obj['mode']!r}, expected one of {MODES}")
        if obj["task_id"] != self.task["task_id"]:
            raise ScoringError(f"{where}: session is for task {obj['task_id']!r} but the task file is {self.task['task_id']!r}")
        self.header = obj

    def _time(self, obj, where) -> float:
        t = obj.get("t")
        if not _is_number(t):
            raise ScoringError(f"{where}: 't' must be a number, got {t!r}")
        if self.t_last is not None and t < self.t_last:
            self._flag("time_out_of_order")
        self.t_last = t if self.t_last is None else max(self.t_last, t)
        return float(t)

    def _check_structure(self, sid, where):
        if not isinstance(sid, str) or sid not in self.structure_ids:
            raise ScoringError(
                f"{where}: unknown structure ID {sid!r}. It must be listed in this session's case manifest "
                f"(assets/<case_id>/manifest.json), spelled exactly the same."
            )

    def _read_pose(self, obj, where):
        t = self._time(obj, where)
        tool = obj["tool"]
        if not isinstance(tool, str) or tool not in self.tool_ids:
            raise ScoringError(f"{where}: unknown tool ID {tool!r}. Known: {sorted(self.tool_ids)}")
        pos = obj["pos"]
        if not (isinstance(pos, list) and len(pos) == 3 and all(_is_number(v) for v in pos)):
            raise ScoringError(f"{where}: 'pos' must be three numbers, got {pos!r}")
        if obj.get("contact") is not None:
            self._check_structure(obj["contact"], where)
        if obj.get("force") is not None and not _is_number(obj["force"]):
            raise ScoringError(f"{where}: 'force' must be a number or null")
        if "rot" in obj:
            rot = obj["rot"]
            if not (isinstance(rot, list) and len(rot) == 4 and all(_is_number(v) for v in rot)):
                raise ScoringError(f"{where}: 'rot' must be a quaternion of four numbers, got {rot!r}")
        if "jaw" in obj and not _is_number(obj["jaw"]):
            raise ScoringError(f"{where}: 'jaw' must be a number, got {obj['jaw']!r}")
        if not all(key in obj for key in ("rot", "jaw", "contact", "force")):
            # No metric needs these, so score anyway, but say the line is incomplete.
            self._flag("pose_missing_fields")
        self.samples.setdefault(tool, []).append((t, float(pos[0]), float(pos[1]), float(pos[2])))

    def _read_event(self, obj, where):
        t = self._time(obj, where)
        event = obj["event"]
        if not isinstance(event, str):
            raise ScoringError(f"{where}: 'event' must be a string")
        name, colon, arg = event.partition(":")
        if name in PLAIN_EVENTS and not colon:
            pass
        elif name == STEP_EVENT:
            if arg not in self.steps:
                raise ScoringError(f"{where}: unknown step {arg!r}. Task {self.task['task_id']} has steps {self.steps}")
        elif name in STRUCTURE_EVENTS:
            self._check_structure(arg, where)
        else:
            raise ScoringError(f"{where}: unknown event {event!r}. The event list in AGENTS.md 2.3 is closed.")
        if "tool" in obj and (not isinstance(obj["tool"], str) or obj["tool"] not in self.tool_ids):
            raise ScoringError(f"{where}: unknown tool ID {obj['tool']!r}. Known: {sorted(self.tool_ids)}")
        if name == "overlay_answer" and not (isinstance(obj.get("id"), str) and _is_int(obj.get("choice"))):
            raise ScoringError(f"{where}: overlay_answer needs a string 'id' and an integer 'choice'")
        if name == "task_start":
            if self.t_start is None:
                self.t_start = t
            else:
                self._flag("duplicate_task_start")
        elif name == "task_end":
            if self.t_end is None:
                self.t_end = t
            else:
                self._flag("duplicate_task_end")
        self.events.append((t, name, arg, obj))

    def _flag(self, flag: str) -> None:
        if flag not in self.flags:
            self.flags.append(flag)

    # -- output -----------------------------------------------------------

    def result(self, overlay_log=None, history_passes=()) -> dict:
        if self.header is None:
            raise ScoringError("empty session: no header line")
        flags = list(self.flags)
        feedback = []

        if self.t_start is None:
            flags.append("no_task_start")
        if self.t_end is None:
            flags.append("no_task_end")
            feedback.append("The recording has no task_end, so this attempt is incomplete.")
        t0 = self.t_start if self.t_start is not None else 0.0
        t1 = self.t_end if self.t_end is not None else max(self.t_last or t0, t0)
        in_window = [e for e in self.events if t0 <= e[0] <= t1]
        if len(in_window) != len(self.events):
            flags.append("events_outside_task_window")

        done = {arg for _, name, arg, _ in in_window if name == STEP_EVENT}
        missing = [step for step in self.steps if step not in done]
        for step in missing:
            flags.append(f"missing_step:{step}")
            feedback.append(f"Step not completed: {step}.")
        complete = self.t_start is not None and self.t_end is not None and not missing

        raw = {
            "time_s": t1 - t0,
            "drops": sum(1 for _, name, _, _ in in_window if name == "drop"),
            "path_m": self._path_length(t0, t1),
            "critical_contacts": sum(1 for _, name, _, _ in in_window if name == "critical_contact"),
        }
        if not all(math.isfinite(value) for value in raw.values()):
            raise ScoringError("times or positions in this recording are too large to measure")
        # Round first, then compare, so the number shown is the number judged.
        metrics = {}
        for name in self.task["metrics"]:
            decimals = METRICS[name][2]
            metrics[name] = round(raw[name], decimals) if decimals else int(raw[name])

        checks = []
        for row in metric_rows(self.task, metrics):
            name, label, unit, decimals = row["id"], row["label"], row["unit"], row["decimals"]
            shown = row["display"]
            if row["unsourced"]:
                flags.append(f"unsourced_target:{name}")
            limits = [(kind, row[kind], row[f"{kind}_met"]) for kind in ("target", "max") if row[kind] is not None]
            if not limits:
                feedback.append(f"{label}: {shown}{unit} (no published target, so no pass line).")
                continue
            for kind, limit, met in limits:
                checks.append(met)
                if kind == "max" and not met:
                    flags.append(f"over_max:{name}")
                if kind == "target" or len(limits) == 1 or not met:
                    bound = f"{limit:g}{unit} target" if kind == "target" else f"limit of {limit:g}{unit}"
                    if met:
                        feedback.append(f"{label}: {shown}{unit}, within the {bound}.")
                    else:
                        over = _fmt(round(row["value"] - limit, decimals), decimals)
                        feedback.append(f"{label}: {shown}{unit}, {over}{unit} over the {bound}.")

        # A sourced rule that was broken fails the attempt. Following the rules is not, on its own,
        # a published pass line: with no sourced limit on any measure the verdict stays null.
        measured = len(checks)
        for rule in rule_results(self.rubric, [(t, name, arg) for t, name, arg, _ in in_window]):
            if rule["broken"] is None:
                flags.append(f"unsourced_rule:{rule['id']}")
                continue
            checks.append(not rule["broken"])
            if rule["broken"]:
                flags.append(f"rule_broken:{rule['id']}")
                feedback.append(f"Rule not followed at {_fmt(round(rule['at'], 2), 2)} s: {rule['text']}")
            elif rule["tested"]:
                feedback.append(f"Rule followed: {rule['text']}")
            else:
                feedback.append(f"Rule not put to the test (no clip or cut recorded): {rule['text']}")

        if not complete:
            passed = False
        elif not measured and all(checks):
            passed = None
            flags.append("no_sourced_targets")
        else:
            passed = all(checks)

        assists, quiz = self._assists_and_quiz(in_window, overlay_log, t0, t1, flags, feedback)

        passes = [p for p in history_passes if p is not None]
        if passed is not None:
            passes.append(passed)
        level = entrustment_level(passes)
        if level is not None:
            attempts = "1 attempt" if len(passes) == 1 else f"{len(passes)} attempts"
            feedback.append(f"Simulated entrustment level {level}, from the pass rate over {attempts} "
                            f"in {self.header['mode']} mode. The mapping is this simulator's own, with no published "
                            "source. Not an official assessment.")

        return {
            "schema_version": SCHEMA_VERSION,
            "session_id": self.header["session_id"],
            "task_id": self.header["task_id"],
            "metrics": metrics,
            "mode": self.header["mode"],
            "assists": assists,
            "quiz": quiz,
            "pass": passed,
            "entrustment_level": level,
            "flags": flags,
            "feedback": feedback,
        }

    def _path_length(self, t0: float, t1: float) -> float:
        """Distance travelled by every tool tip between task_start and task_end, summed."""
        total = 0.0
        for tool in sorted(self.samples):
            points = sorted((s for s in self.samples[tool] if t0 <= s[0] <= t1), key=lambda s: s[0])
            for a, b in zip(points, points[1:]):
                total += math.dist(a[1:], b[1:])
        return total

    def _assists_and_quiz(self, in_window, overlay_log, t0, t1, flags, feedback):
        """`overlay_log` is None or (session_id, commands) from load_overlay_log."""
        mode = self.header["mode"]
        # A question counts once it is asked, even if the task ends before the answer.
        talks = sum(1 for _, name, _, _ in in_window if name == "talk_start")
        answers = [raw for _, name, _, raw in in_window if name == "overlay_answer"]
        hints = 0
        quiz = {"asked": 0, "correct": 0}

        if overlay_log is None:
            # B's telemetry does not say which cards C showed. Without C's log,
            # hints cannot be counted and quiz answers cannot be marked.
            flags.append("hints_uncounted_no_overlay_log")
            if answers:
                quiz = {"asked": len({a["id"] for a in answers}), "correct": None}
                flags.append("quiz_unscored_no_overlay_log")
        else:
            log_session, commands = overlay_log
            if log_session is None:
                flags.append("overlay_log_names_no_session")
            elif log_session != self.header["session_id"]:
                raise ScoringError(f"overlay log is for session {log_session!r}, "
                                   f"not {self.header['session_id']!r}")
            commands = cards_in_window(commands, t0, t1)
            # Decision cards (a `role` in C's log) are drawn as quiz cards but are not quiz
            # questions: they are read by the five-area assessment (areas.py), not marked here.
            decisions = {cmd["id"] for cmd in commands if cmd.get("role")}
            commands = [cmd for cmd in commands if cmd["id"] not in decisions]
            answers = [answer for answer in answers if answer["id"] not in decisions]
            hints = sum(1 for cmd in commands if cmd["kind"] == "hint")
            marks = quiz_marks(answers, commands)
            flags.extend(f"overlay_answer_unknown_id:{mark['id']}" for mark in marks if not mark["known"])
            quiz = {"asked": sum(1 for cmd in commands if cmd["kind"] == "quiz"),
                    "correct": sum(1 for mark in marks if mark["counted"] and mark["correct"])}

        if mode == "assessed":
            # Contract 4: no hints and no quiz cards in assessed mode. Questions
            # about controls and safety are allowed and are not assists.
            if hints or quiz["asked"] or answers:
                flags.append("hint_or_quiz_in_assessed_mode")
            assists = hints
        else:
            assists = hints + talks
        if assists:
            feedback.append(f"Assists used: {assists}.")
        if quiz["asked"] and quiz["correct"] is not None:
            feedback.append(f"Quiz: {quiz['correct']} of {quiz['asked']} correct.")
        return assists, quiz


def cards_in_window(commands: list, t0: float, t1: float) -> list:
    """Cards shown outside the task window are not part of the attempt."""
    return [cmd for cmd in commands if "t" not in cmd or t0 <= cmd["t"] <= t1]


def quiz_marks(answers: list, commands: list) -> list:
    """Mark each recorded `overlay_answer` against the cards C showed.

    The one place a quiz answer is marked. Only the first answer to a card
    counts toward the score; later ones are marked but not counted.
    """
    cards = {cmd["id"]: cmd for cmd in commands if cmd["kind"] == "quiz"}
    seen, marks = set(), []
    for answer in answers:
        card = cards.get(answer["id"])
        if card is None:
            marks.append({"id": answer["id"], "known": False, "counted": False, "correct": None})
            continue
        marks.append({"id": answer["id"], "known": True, "counted": answer["id"] not in seen,
                      "correct": answer["choice"] == card["answer"], "choice": answer["choice"],
                      "text": card.get("text"), "options": card.get("options"), "answer": card["answer"]})
        seen.add(answer["id"])
    return marks


def metric_rows(task: dict, metrics: dict) -> list:
    """Each metric of a task beside its sourced limits and whether it met them.

    The one place a metric is compared with a target. The scorer's pass
    decision and any screen that shows "met" or "not met" both read this, so
    they cannot disagree. A limit without a source is dropped (AGENTS.md 2.6).
    """
    rows = []
    for name, spec in task["metrics"].items():
        if name not in metrics:
            continue
        label, unit, decimals = METRICS[name]
        value = metrics[name]
        sourced = _has_source(spec)
        has_limit = "target" in spec or "max" in spec
        row = {"id": name, "label": label, "unit": unit, "decimals": decimals, "value": value,
               "display": _fmt(value, decimals), "source": spec.get("source") if sourced else None,
               "unsourced": has_limit and not sourced}
        for kind in ("target", "max"):
            limit = spec.get(kind) if sourced else None
            row[kind] = limit
            row[f"{kind}_met"] = None if limit is None else value <= limit
        rows.append(row)
    return rows


MIN_ATTEMPTS_FOR_LEVEL = 3  # one or two attempts say nothing about a rate


def entrustment_level(passes) -> int | None:
    """SIMULATED level from pass rate on one task (AGENTS.md section 4, point 14).

    A placeholder mapping for the demo. The cut points are this project's own
    and have no published source; the feedback line says so. It is not an ABS
    assessment and the UI must label it "simulated". Fewer than three judged
    attempts give no level. `passes` is the pass/fail of each attempt by one
    learner on one task in one mode; practice and assessed are never mixed.
    """
    passes = list(passes)
    if len(passes) < MIN_ATTEMPTS_FOR_LEVEL:
        return None
    rate = sum(1 for p in passes if p) / len(passes)
    if rate == 0:
        return 1
    if rate < 0.5:
        return 2
    if rate < 0.8:
        return 3
    return 4


# --------------------------------------------------------------------------
# Files and command line
# --------------------------------------------------------------------------

def read_header(session_path: Path) -> dict:
    try:
        with open(session_path, encoding="utf-8") as fh:
            for line in fh:
                if line.strip():
                    return json.loads(line)
    except (OSError, UnicodeDecodeError) as err:
        raise ScoringError(f"session {session_path}: cannot be read as UTF-8 text ({err})") from None
    raise ScoringError(f"{session_path}: empty file")


def score_file(session_path, task=None, *, contracts_dir=None, assets_dir=None,
               overlay_log_path=None, history_dir=None, rubrics_dir=None) -> dict:
    """Score one recorded session. Paths default to the repo layout."""
    session_path = Path(session_path)
    contracts_dir = Path(contracts_dir) if contracts_dir else REPO / "contracts"
    assets_dir = Path(assets_dir) if assets_dir else REPO / "assets"
    if rubrics_dir is not None and not Path(rubrics_dir).is_dir():
        raise ScoringError(f"rubrics folder {rubrics_dir} does not exist")
    rubrics_dir = Path(rubrics_dir) if rubrics_dir else REPO / "edu" / "data" / "rubrics"
    try:
        header = read_header(session_path)
    except json.JSONDecodeError as err:
        raise ScoringError(f"{session_path}:1: header is not valid JSON ({err.msg})") from None
    if not isinstance(header, dict) or "task_id" not in header:
        raise ScoringError(f"{session_path}:1: first line is not a session header")
    if not (isinstance(header["task_id"], str) and PLAIN_ID.fullmatch(header["task_id"])):
        raise ScoringError(f"{session_path}:1: task_id {header['task_id']!r} is not a task ID such as 'fls_peg_transfer'")
    if task is None:
        task = load_task(contracts_dir / "tasks" / f"{header['task_id']}.json")
    elif not isinstance(task, dict):
        task = load_task(task)
    structures, tools = load_known_ids(header.get("case_id"), assets_dir, contracts_dir)

    # A session scored against another task's file is rejected by the scorer below; read no rubric for it.
    rubric = (load_rubric(rubrics_dir / f"{header['task_id']}.json", task)
              if task.get("task_id") == header["task_id"] else None)
    scorer = SessionScorer(task, structures, tools, rubric)
    text = _read_text(session_path, "session")
    lines = [(n, line) for n, line in enumerate(text.splitlines(), 1) if line.strip()]
    for index, (lineno, line) in enumerate(lines):
        where = f"{session_path}:{lineno}"
        try:
            obj = json.loads(line)
        except json.JSONDecodeError as err:
            if index == len(lines) - 1 and index > 0 and not text.rstrip(" \t").endswith("\n"):
                # A crash can cut the last line short: it then has no newline.
                # Score what was recorded. A complete bad line is still an error.
                scorer._flag("truncated_last_line")
                break
            raise ScoringError(f"{where}: not valid JSON ({err.msg})") from None
        except RecursionError:
            raise ScoringError(f"{where}: line is nested too deeply to read") from None
        try:
            scorer.feed(obj, where)
        except ScoringError:
            raise
        except (TypeError, ValueError, OverflowError, KeyError) as err:
            raise ScoringError(f"{where}: malformed line ({type(err).__name__}: {err})") from None

    overlay_log = load_overlay_log(overlay_log_path) if overlay_log_path else None
    if history_dir and not Path(history_dir).is_dir():
        raise ScoringError(f"history folder {history_dir} does not exist")
    history, skipped = (_history_passes(history_dir, header, task, contracts_dir, assets_dir, rubrics_dir)
                        if history_dir else ([], []))
    result = scorer.result(overlay_log, history)
    result["flags"].extend(f"history_skipped:{name}" for name in skipped)
    return result


def _history_passes(history_dir, header, task, contracts_dir, assets_dir, rubrics_dir=None):
    """Pass/fail of the same learner's other attempts at this task in this mode."""
    passes, skipped = [], []
    for path in sorted(Path(history_dir).glob("*.jsonl")):
        if path.name.endswith(".overlay.jsonl"):
            continue
        try:
            other = read_header(path)
            same = (isinstance(other, dict)
                    and all(other.get(k) == header.get(k) for k in ("user_id", "task_id", "mode"))
                    and other.get("session_id") != header.get("session_id"))
            if same:
                passes.append(score_file(path, task, contracts_dir=contracts_dir, assets_dir=assets_dir,
                                         rubrics_dir=rubrics_dir)["pass"])
        except Exception:  # one unreadable neighbour must never stop this score
            skipped.append(path.name)
    return passes, skipped


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(prog="python -m edu.scorer", description="Score a recorded session (.jsonl).")
    parser.add_argument("session", type=Path, help="session file written by the simulator")
    parser.add_argument("--task", type=Path, help="task file (default: <contracts>/tasks/<task_id>.json)")
    parser.add_argument("--contracts", type=Path, default=REPO / "contracts", help="contracts folder")
    parser.add_argument("--assets", type=Path, default=REPO / "assets", help="assets folder holding <case_id>/manifest.json")
    parser.add_argument("--overlay-log", type=Path, help="C's log of overlay commands sent, for hints and quiz scoring")
    parser.add_argument("--history", type=Path, help="folder of the learner's other sessions, for the simulated entrustment level")
    parser.add_argument("--rubrics", type=Path, help="folder of rubric files (default: edu/data/rubrics)")
    parser.add_argument("--out", type=Path, help="write the score here instead of printing it")
    args = parser.parse_args(argv)
    try:
        result = score_file(args.session, args.task, contracts_dir=args.contracts, assets_dir=args.assets,
                            overlay_log_path=args.overlay_log, history_dir=args.history, rubrics_dir=args.rubrics)
        text = json.dumps(result, indent=2, allow_nan=False) + "\n"
        if args.out:
            args.out.parent.mkdir(parents=True, exist_ok=True)
            args.out.write_text(text, encoding="utf-8")
        else:
            sys.stdout.write(text)
    except (ScoringError, OSError, ValueError, RecursionError) as err:
        print(f"scorer: {err}", file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
