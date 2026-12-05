#!/usr/bin/env python3
"""Checks task files (Contract 3) and site profiles without Unity. Standard library only.

Applies the same rules as the C# loaders in unity/Assets/Scripts/Runtime/Config
(TaskDefinition.cs, SiteProfile.cs). See unity/docs/customization.md, "Validation rules".

Usage (from the repo root):
    python3 unity/tools/check_config.py task contracts/tasks/fls_peg_transfer.json [FILE...]
    python3 unity/tools/check_config.py profile unity/config/profiles/example_peg.json [FILE...]
                                        [--tasks-dir DIR] [--assets-dir DIR]

Task files: the expected task_id is the file name stem.
Profiles: the expected profile_id is the file name stem. Defaults: --tasks-dir <repo>/contracts/tasks,
--assets-dir <repo>/assets, where <repo> is the nearest parent folder holding AGENTS.md.

Output: "FILE: error: msg" and "FILE: warning: msg". Exit 0 no errors, 1 errors, 2 a file cannot be read.

Import use:
    from check_config import check_task, check_profile
    errors, warnings = check_task("contracts/tasks/chole_cvs.json")
    errors, warnings = check_profile("unity/config/profiles/example_chole.json", tasks_dir, assets_dir)
"""
import argparse
import json
import math
import os
import re
import sys

SCHEMA_VERSION = 1

# AGENTS.md 2.3 closed task list.
KNOWN_TASK_IDS = ("fls_peg_transfer", "fls_pattern_cut", "chole_cvs")
BOX_TRAINER_TASK_IDS = ("fls_peg_transfer", "fls_pattern_cut")
BOX_TRAINER_CASE_ID = "case_000"
CHOLE_CVS = "chole_cvs"
MODES = ("practice", "assessed")

TASK_KEYS = ("schema_version", "task_id", "steps", "metrics")
METRIC_KEYS = ("target", "max", "source")
PROFILE_KEYS = ("schema_version", "profile_id", "site", "case_id", "task_id", "room_id", "mode")

_SNAKE_RE = re.compile(r"[a-z0-9_]+")
_CASE_RE = re.compile(r"case_[0-9]{3}")


class Unreadable(Exception):
    """The file is missing or cannot be read (CLI exit 2)."""


def is_snake_id(s):
    """ConfigRules.IsSnakeId: non-empty, only a-z, 0-9 and '_'."""
    return isinstance(s, str) and _SNAKE_RE.fullmatch(s) is not None


def is_case_id(s):
    """ConfigRules.IsCaseId: case_ plus exactly three digits."""
    return isinstance(s, str) and _CASE_RE.fullmatch(s) is not None


def is_num(v):
    """A JSON number. bool is an int in Python, so it is rejected."""
    return isinstance(v, (int, float)) and not isinstance(v, bool)


def describe(v, present=True):
    if not present:
        return "missing"
    if v is None:
        return "null"
    if isinstance(v, bool):
        return "true" if v else "false"
    if isinstance(v, str):
        return f'the string "{v}"'
    if isinstance(v, (int, float)):
        return repr(v)
    if isinstance(v, list):
        return "an array"
    if isinstance(v, dict):
        return "an object"
    return type(v).__name__


# ---- JSON reading -----------------------------------------------------------------------------

def _no_dupes(pairs):
    d = {}
    for k, v in pairs:
        if k in d:
            raise ValueError(f"duplicate key '{k}'")
        d[k] = v
    return d


def _bad_const(c):
    raise ValueError(f"non-finite number {c}")


def _finite_float(text):
    v = float(text)
    if not math.isfinite(v):
        raise ValueError(f"number out of range: {text}")
    return v


def _finite_int(text):
    v = int(text)
    try:
        float(v)
    except OverflowError:
        raise ValueError(f"number out of range: {text}") from None
    return v


def parse_json(text):
    """Strict JSON: duplicate keys, NaN, Infinity and out-of-range numbers raise ValueError."""
    try:
        return json.loads(text, object_pairs_hook=_no_dupes, parse_constant=_bad_const,
                          parse_float=_finite_float, parse_int=_finite_int)
    except RecursionError:
        raise ValueError("nested too deeply") from None


def read_text(path):
    """Reads UTF-8 (a BOM is dropped, as File.ReadAllText does). Raises Unreadable."""
    if not os.path.isfile(path):
        raise Unreadable("file not found")
    try:
        with open(path, "rb") as f:
            data = f.read()
    except OSError as e:
        raise Unreadable(f"cannot read file ({e.strerror or e})") from None
    try:
        return data.decode("utf-8-sig")
    except UnicodeDecodeError as e:
        raise Unreadable(f"not UTF-8 ({e.reason} at byte {e.start})") from None


def _json_error(e):
    if isinstance(e, json.JSONDecodeError):
        return f"malformed JSON at line {e.lineno} col {e.colno}: {e.msg}"
    return f"malformed JSON: {e}"


def _stem(path):
    name = os.path.basename(path)
    return name[:-5] if name.endswith(".json") else os.path.splitext(name)[0]


# ---- task files (Contract 3, owned by C) ------------------------------------------------------

def _no_source(name, key):
    return (f"metric '{name}' {key} has no source; shown as raw metric without a pass line "
            f"(AGENTS.md 2.6)")


def check_task_text(text, expected_task_id):
    """Rules of TaskDefinition.Parse. Returns (errors, warnings). expected_task_id None skips the name match."""
    errors, warnings = [], []

    def err(what):
        errors.append(f"{what}. Tell C.")

    try:
        root = parse_json(text)
    except ValueError as e:
        err(_json_error(e))
        return errors, warnings
    if not isinstance(root, dict):
        err("root must be a JSON object")
        return errors, warnings

    sv = root.get("schema_version")
    # Only the integer 1: "1", 1.0, true and 2 are all errors.
    if not (type(sv) is int and sv == SCHEMA_VERSION):
        err(f"schema_version is {describe(sv, 'schema_version' in root)}; this build reads {SCHEMA_VERSION}")

    tid = root.get("task_id")
    if not isinstance(tid, str):
        err(f"task_id is {describe(tid, 'task_id' in root)}; expected a string")
    elif not is_snake_id(tid):
        err(f"task_id '{tid}' must be lowercase letters, digits and '_'")
    elif expected_task_id is not None and tid != expected_task_id:
        err(f"task_id '{tid}' does not match the file name '{expected_task_id}'")
    elif tid not in KNOWN_TASK_IDS:
        err(f"task_id '{tid}' is not in AGENTS.md 2.3 task list")

    steps = root.get("steps")
    if not isinstance(steps, list):
        err(f"steps is {describe(steps, 'steps' in root)}; expected an array of step names")
    elif not steps:
        err("steps is empty; expected at least one step")
    else:
        seen = set()
        for i, step in enumerate(steps):
            if not isinstance(step, str):
                err(f"steps[{i}] is {describe(step)}; expected a string")
            elif not is_snake_id(step):
                # step_complete:<step> must be a valid closed-list event; snake case implies it.
                err(f"steps[{i}] '{step}' must be lowercase letters, digits and '_'")
            elif step in seen:
                err(f"steps[{i}] '{step}' is a duplicate")
            else:
                seen.add(step)

    metrics = root.get("metrics")
    if not isinstance(metrics, dict):
        err(f"metrics is {describe(metrics, 'metrics' in root)}; expected an object")
    else:
        for name, m in metrics.items():
            if not is_snake_id(name):
                err(f"metric name '{name}' must be lowercase letters, digits and '_'")
                continue
            if not isinstance(m, dict):
                err(f"metric '{name}' is {describe(m)}; expected an object")
                continue
            limits = {}
            for key in ("target", "max"):
                if key not in m:
                    continue
                v = m[key]
                if not is_num(v):
                    err(f"metric '{name}' {key} is {describe(v)}; expected a number")
                elif v < 0:
                    err(f"metric '{name}' {key} is {v!r}; must be 0 or more")
                else:
                    limits[key] = v
            src = m.get("source")
            if src is not None and not isinstance(src, str):
                err(f"metric '{name}' source is {describe(src)}; expected a string")
            elif src is None or not src.strip():
                for key in ("target", "max"):
                    if key in limits:
                        warnings.append(_no_source(name, key))
            for key in m:
                if key not in METRIC_KEYS:
                    warnings.append(f"metric '{name}' has unknown key '{key}'; ignored")

    for key in root:
        if key not in TASK_KEYS:
            warnings.append(f"unknown top-level key '{key}'; ignored")
    return errors, warnings


def check_task(path):
    """Checks one task file; expected task_id is the file stem. Returns (errors, warnings).

    A missing or unreadable file is one error (the CLI turns it into exit 2)."""
    try:
        text = read_text(path)
    except Unreadable as e:
        return [f"{e}. Tell C."], []
    return check_task_text(text, _stem(path))


# ---- site profiles (B's own format) -----------------------------------------------------------

def check_profile_text(text, expected_profile_id):
    """Rules of SiteProfile.Parse (format only). Returns (errors, warnings, values)."""
    errors, values = [], {}

    def err(what):
        errors.append(f"{what}.")

    try:
        root = parse_json(text)
    except ValueError as e:
        err(f"not valid JSON ({_json_error(e)})")
        return errors, [], values
    if not isinstance(root, dict):
        err("root must be a JSON object")
        return errors, [], values

    for key in root:
        if key not in PROFILE_KEYS:
            err(f"unknown key '{key}'; allowed: {', '.join(PROFILE_KEYS)}")

    sv = root.get("schema_version")
    if sv is None:
        err(f"schema_version is missing; this build reads {SCHEMA_VERSION}")
    elif not (type(sv) is int and sv == SCHEMA_VERSION):
        err(f"schema_version is {describe(sv)}; this build reads {SCHEMA_VERSION}")

    pid = root.get("profile_id")
    if pid is None:
        err("profile_id is missing")
    elif not isinstance(pid, str):
        err(f"profile_id must be a string, got {describe(pid)}")
    elif pid == "":
        err("profile_id is empty")
    elif not is_snake_id(pid):
        err(f"profile_id '{pid}' must be lowercase letters, digits and underscores")
    elif expected_profile_id is not None and pid != expected_profile_id:
        err(f"profile_id '{pid}' must equal the file name '{expected_profile_id}'")
    else:
        values["profile_id"] = pid

    for key in ("site", "case_id", "task_id", "room_id", "mode"):
        v = root.get(key)
        if v is None:  # absent or null: unset
            values[key] = None
        elif not isinstance(v, str):
            err(f"{key} must be a string, got {describe(v)}")
            values[key] = None
        elif not v.strip():
            err(f"{key} is empty; remove the key instead")
            values[key] = None
        else:
            values[key] = v

    named = [k for k in ("case_id", "task_id", "room_id", "mode") if root.get(k) is not None]
    if not named:
        err("names nothing; set at least one of case_id, task_id, room_id, mode")

    case_id, task_id = values.get("case_id"), values.get("task_id")
    room_id, mode = values.get("room_id"), values.get("mode")
    if case_id is not None and not is_case_id(case_id):
        err(f"case_id '{case_id}' must look like case_000 (AGENTS.md 2.3)")
        values["case_id"] = None
    if task_id is not None:
        if not is_snake_id(task_id):
            err(f"task_id '{task_id}' must be lowercase letters, digits and underscores")
            values["task_id"] = None
        elif task_id not in KNOWN_TASK_IDS:
            err(f"task_id '{task_id}' is not in the AGENTS.md 2.3 task list ({', '.join(KNOWN_TASK_IDS)})")
            values["task_id"] = None
    if room_id is not None and not is_snake_id(room_id):
        err(f"room_id '{room_id}' must be lowercase letters, digits and underscores")
    if mode is not None and mode not in MODES:
        err(f"mode '{mode}' must be '{MODES[0]}' or '{MODES[1]}'")
    return errors, [], values


def check_profile(path, tasks_dir, assets_dir):
    """Checks one profile: format, then the cross checks of SiteProfile.LoadFile. Returns (errors, warnings).

    tasks_dir and assets_dir may be None; a check that needs one then fails, as in C#.
    Cross checks run only when the format checks pass (C# throws at the first format error)."""
    try:
        text = read_text(path)
    except Unreadable as e:
        return [f"{e}."], []
    errors, warnings, v = check_profile_text(text, _stem(path))
    if errors:
        return errors, warnings

    case_id, task_id = v["case_id"], v["task_id"]
    if task_id in BOX_TRAINER_TASK_IDS and case_id is not None and case_id != BOX_TRAINER_CASE_ID:
        errors.append(f"task_id '{task_id}' is a box-trainer task and needs case_id "
                      f"'{BOX_TRAINER_CASE_ID}', got '{case_id}'.")
    if task_id == CHOLE_CVS and case_id == BOX_TRAINER_CASE_ID:
        errors.append(f"task_id '{CHOLE_CVS}' needs a scan case, not '{BOX_TRAINER_CASE_ID}' (the box trainer).")

    if case_id is not None and case_id != BOX_TRAINER_CASE_ID:
        if not assets_dir:
            errors.append(f"case_id '{case_id}' needs the assets folder, which was not found. Ask A.")
        else:
            manifest = os.path.join(assets_dir, case_id, "manifest.json")
            if not os.path.isfile(manifest):
                errors.append(f"case_id '{case_id}' has no manifest at {manifest}. Ask A.")

    if task_id is not None:
        if not tasks_dir:
            errors.append(f"task_id '{task_id}' needs the tasks folder (contracts/tasks or --tasks-dir), "
                          f"which was not found.")
        else:
            task_path = os.path.join(tasks_dir, task_id + ".json")
            t_err, t_warn = check_task(task_path)
            errors.extend(f"task file {task_path}: {m}" for m in t_err)
            warnings.extend(f"task file {task_path}: {m}" for m in t_warn)
    return errors, warnings


# ---- CLI --------------------------------------------------------------------------------------

def find_repo_root(start=None):
    """Nearest folder at or above start (default: this script) holding AGENTS.md, else None."""
    d = os.path.abspath(start or os.path.dirname(os.path.abspath(__file__)))
    while True:
        if os.path.isfile(os.path.join(d, "AGENTS.md")):
            return d
        parent = os.path.dirname(d)
        if parent == d:
            return None
        d = parent


def main(argv=None):
    ap = argparse.ArgumentParser(description="Check Contract 3 task files and site profiles without Unity.")
    sub = ap.add_subparsers(dest="kind", required=True)
    pt = sub.add_parser("task", help="check contracts/tasks/<task_id>.json files")
    pt.add_argument("files", nargs="+", metavar="FILE")
    pp = sub.add_parser("profile", help="check unity/config/profiles/<profile_id>.json files")
    pp.add_argument("files", nargs="+", metavar="FILE")
    pp.add_argument("--tasks-dir", help="folder of task files (default <repo>/contracts/tasks)")
    pp.add_argument("--assets-dir", help="assets folder with <case_id>/manifest.json (default <repo>/assets)")
    a = ap.parse_args(argv)

    tasks_dir = assets_dir = None
    if a.kind == "profile":
        root = find_repo_root()
        tasks_dir = a.tasks_dir or (os.path.join(root, "contracts", "tasks") if root else None)
        assets_dir = a.assets_dir or (os.path.join(root, "assets") if root else None)

    any_errors = unreadable = False
    for path in a.files:
        try:
            read_text(path)
        except Unreadable as e:
            print(f"{path}: error: {e}", file=sys.stderr)
            unreadable = True
            continue
        if a.kind == "task":
            errors, warnings = check_task(path)
        else:
            errors, warnings = check_profile(path, tasks_dir, assets_dir)
        for m in warnings:
            print(f"{path}: warning: {m}")
        for m in errors:
            print(f"{path}: error: {m}")
        if errors:
            any_errors = True
        else:
            print(f"OK: {path} ({len(warnings)} warning(s))")
    if unreadable:
        return 2
    return 1 if any_errors else 0


if __name__ == "__main__":
    sys.exit(main())
