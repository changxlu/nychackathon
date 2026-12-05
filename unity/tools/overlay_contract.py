#!/usr/bin/env python3
"""Contract 4 (AGENTS.md section 3) checks for overlay commands, replies and scenario files.

Usage (import only):
    from overlay_contract import validate_command, check_command, show, clear, dumps
    errors, warnings = validate_command({"cmd": "overlay_clear", "id": "q_014"})
    check_command(show("q_1", "quiz", "Which structure is this?", options=["a", "b"]))  # raises CommandError

The contract is the rule, not Unity's leniency: Unity ignores many bad commands with a warning,
this module refuses them (overlay_clear without id, unknown structure ids, extra keys).
Warnings cover things the contract allows but Unity treats specially (more than 9 options,
text over 1200 characters, anchor on a caption, ttl_s 0 or missing).

Scenario file format (tools/conformance/scenarios/*.json):
    {"name": str, "description": str, "steps": [step, ...]}   no other keys
    step: exactly one of "send" (object, validated), "send_raw" (string, never validated),
          "wait_s" (number >= 0), "expect" (object, matched as a subset of a received object);
          optional "timeout_s" (number > 0, only with expect, default 10) and "note" (string).
"""
import json
import math
import sys
from pathlib import Path

TOOLS = Path(__file__).resolve().parent
if str(TOOLS) not in sys.path:
    sys.path.insert(0, str(TOOLS))

from validate_session import STRUCTURE_IDS, load_extra_ids, load_manifest  # noqa: E402

CMDS = ("overlay_show", "overlay_clear")
KINDS = ("quiz", "hint", "label", "caption")
SHOW_KEYS = {"cmd", "id", "kind", "text", "options", "anchor", "highlight", "ttl_s", "pause"}
CLEAR_KEYS = {"cmd", "id"}
REPLY_EVENTS = ("overlay_answer", "talk_start", "talk_end")

SCENARIOS_DIR = TOOLS / "conformance" / "scenarios"
IDS_JSON = TOOLS.parents[1] / "contracts" / "ids.json"

MAX_KEYED_OPTIONS = 9      # Unity answers quiz cards with number keys 1-9
MAX_TEXT_CHARS = 1200      # Unity cuts text after this
DEFAULT_EXPECT_TIMEOUT_S = 10.0

ACTION_KEYS = ("send", "send_raw", "wait_s", "expect")
STEP_KEYS = set(ACTION_KEYS) | {"timeout_s", "note"}
SCENARIO_KEYS = {"name", "description", "steps"}


class CommandError(ValueError):
    pass


class _Missing:
    def __repr__(self):
        return "MISSING"


MISSING = _Missing()  # show(anchor=...) default: leave the anchor key out


def _is_num(v):
    return isinstance(v, (int, float)) and not isinstance(v, bool) and math.isfinite(v)


def default_structure_ids():
    ids = set(STRUCTURE_IDS)
    if IDS_JSON.is_file():
        ids |= load_extra_ids(IDS_JSON)
    return ids


def load_structure_ids(manifest=None, ids=None):
    if manifest:
        out = set(load_manifest(manifest)[1])
    else:
        out = default_structure_ids()
    if ids:
        out |= load_extra_ids(ids)
    return out


def validate_command(obj, structure_ids=None):
    """Contract 4 C-to-B command -> (errors, warnings), both lists of strings."""
    errors, warnings = [], []
    if not isinstance(obj, dict):
        return [f"command must be a JSON object, got {type(obj).__name__}"], warnings
    if structure_ids is None:
        structure_ids = default_structure_ids()
    cmd = obj.get("cmd")
    if cmd not in CMDS:
        errors.append(f"cmd must be one of {', '.join(CMDS)}, got {cmd!r}")
        return errors, warnings
    oid = obj.get("id")
    if "id" not in obj:
        errors.append(f"{cmd} needs an 'id'")
    elif not isinstance(oid, str) or not oid:
        errors.append(f"'id' must be a non-empty string, got {oid!r}")

    if cmd == "overlay_clear":
        extra = sorted(set(obj) - CLEAR_KEYS)
        if extra:
            errors.append(f"overlay_clear takes only cmd and id, extra keys: {', '.join(extra)}")
        return errors, warnings

    extra = sorted(set(obj) - SHOW_KEYS)
    if extra:
        errors.append(f"overlay_show has keys outside Contract 4: {', '.join(extra)}")
    kind = obj.get("kind")
    if kind not in KINDS:
        errors.append(f"kind must be one of {', '.join(KINDS)}, got {kind!r}")
    text = obj.get("text")
    if "text" not in obj:
        errors.append("overlay_show needs 'text'")
    elif not isinstance(text, str):
        errors.append(f"'text' must be a string, got {type(text).__name__}")
    elif len(text) > MAX_TEXT_CHARS:
        warnings.append(f"text is {len(text)} characters; Unity cuts it at {MAX_TEXT_CHARS}")

    if "options" in obj:
        opts = obj["options"]
        if kind in KINDS and kind != "quiz":
            errors.append(f"'options' is only for kind quiz, not {kind}")
        if (not isinstance(opts, list) or not opts
                or not all(isinstance(o, str) and o for o in opts)):
            errors.append(f"'options' must be a non-empty list of non-empty strings, got {opts!r}")
        elif len(opts) > MAX_KEYED_OPTIONS:
            warnings.append(f"{len(opts)} options; Unity number keys reach only {MAX_KEYED_OPTIONS}")
    elif kind == "quiz":
        errors.append("a quiz needs 'options'")

    if "anchor" in obj:
        anchor = obj["anchor"]
        if anchor is not None:
            if not isinstance(anchor, str):
                errors.append(f"'anchor' must be a structure id or null, got {anchor!r}")
            elif anchor not in structure_ids:
                errors.append(f"unknown structure id in 'anchor': {anchor!r} (AGENTS.md 4.9)")
            if kind == "caption":
                warnings.append("anchor on a caption is ignored by Unity")

    if "highlight" in obj:
        hl = obj["highlight"]
        if not isinstance(hl, list):
            errors.append(f"'highlight' must be a list of structure ids, got {hl!r}")
        else:
            for h in hl:
                if not isinstance(h, str):
                    errors.append(f"'highlight' items must be structure id strings, got {h!r}")
                elif h not in structure_ids:
                    errors.append(f"unknown structure id in 'highlight': {h!r} (AGENTS.md 4.9)")

    if "ttl_s" in obj:
        ttl = obj["ttl_s"]
        if not _is_num(ttl) or ttl < 0:
            errors.append(f"'ttl_s' must be a finite number >= 0, got {ttl!r}")
        elif ttl == 0:
            warnings.append("ttl_s 0: the card stays until overlay_clear")
    else:
        warnings.append("no ttl_s: the card stays until overlay_clear")

    if "pause" in obj and not isinstance(obj["pause"], bool):
        errors.append(f"'pause' must be true or false, got {obj['pause']!r}")
    return errors, warnings


def check_command(obj, structure_ids=None):
    errors, _ = validate_command(obj, structure_ids)
    if errors:
        raise CommandError("; ".join(errors))


def show(id, kind, text, *, options=None, anchor=MISSING, highlight=None, ttl_s=None, pause=None):
    """overlay_show dict in Contract 4 key order. None fields are left out; anchor only when passed."""
    obj = {"cmd": "overlay_show", "id": id, "kind": kind}
    if text is not None:
        obj["text"] = text
    if options is not None:
        obj["options"] = list(options)
    if anchor is not MISSING:
        obj["anchor"] = anchor
    if highlight is not None:
        obj["highlight"] = list(highlight)
    if ttl_s is not None:
        obj["ttl_s"] = ttl_s
    if pause is not None:
        obj["pause"] = pause
    return obj


def clear(id):
    return {"cmd": "overlay_clear", "id": id}


def dumps(obj):
    return json.dumps(obj, separators=(",", ":"))


def classify_line(text):
    """"header" | "pose" | "event" | "other", same rule as ws_client.py."""
    if not isinstance(text, str):
        return "other"
    try:
        o = json.loads(text)
    except (ValueError, RecursionError):
        return "other"
    if not isinstance(o, dict):
        return "other"
    return ("header" if "schema_version" in o else
            "event" if "event" in o else
            "pose" if "pos" in o else "other")


def check_reply(obj):
    """Contract 4 B-to-C reply event -> list of violations. Other events -> [] (not checked here)."""
    if not isinstance(obj, dict):
        return []
    ev = obj.get("event")
    if ev not in REPLY_EVENTS:
        return []
    errors = []
    want = {"t", "event", "id", "choice"} if ev == "overlay_answer" else {"t", "event"}
    missing = sorted(want - set(obj))
    extra = sorted(set(obj) - want)
    if missing:
        errors.append(f"{ev}: missing keys {', '.join(missing)}")
    if extra:
        errors.append(f"{ev}: extra keys {', '.join(extra)}")
    if "t" in obj and (not _is_num(obj["t"]) or obj["t"] < 0):
        errors.append(f"{ev}: 't' must be a finite number >= 0, got {obj['t']!r}")
    if ev == "overlay_answer":
        if "id" in obj and (not isinstance(obj["id"], str) or not obj["id"]):
            errors.append(f"overlay_answer: 'id' must be a non-empty string, got {obj['id']!r}")
        ch = obj.get("choice")
        if "choice" in obj and (not isinstance(ch, int) or isinstance(ch, bool) or ch < 0):
            errors.append(f"overlay_answer: 'choice' must be an integer >= 0 (zero-based), got {ch!r}")
    return errors


def _scenario_shape_errors(obj):
    if not isinstance(obj, dict):
        return ["scenario must be a JSON object"]
    errors = []
    extra = sorted(set(obj) - SCENARIO_KEYS)
    if extra:
        errors.append(f"scenario has unknown keys: {', '.join(extra)}")
    for key in ("name", "description"):
        if not isinstance(obj.get(key), str):
            errors.append(f"scenario '{key}' must be a string")
    steps = obj.get("steps")
    if not isinstance(steps, list):
        errors.append("scenario 'steps' must be a list")
        return errors
    for i, st in enumerate(steps, 1):
        where = f"step {i}"
        if not isinstance(st, dict):
            errors.append(f"{where}: must be an object")
            continue
        extra = sorted(set(st) - STEP_KEYS)
        if extra:
            errors.append(f"{where}: unknown keys {', '.join(extra)}")
        actions = [k for k in ACTION_KEYS if k in st]
        if len(actions) != 1:
            errors.append(f"{where}: needs exactly one of {', '.join(ACTION_KEYS)}, has {actions or 'none'}")
        if "send" in st and not isinstance(st["send"], dict):
            errors.append(f"{where}: 'send' must be an object")
        if "send_raw" in st and not isinstance(st["send_raw"], str):
            errors.append(f"{where}: 'send_raw' must be a string")
        if "wait_s" in st and (not _is_num(st["wait_s"]) or st["wait_s"] < 0):
            errors.append(f"{where}: 'wait_s' must be a number >= 0")
        if "expect" in st and not isinstance(st["expect"], dict):
            errors.append(f"{where}: 'expect' must be an object")
        if "timeout_s" in st:
            if "expect" not in st:
                errors.append(f"{where}: 'timeout_s' is only allowed with 'expect'")
            if not _is_num(st["timeout_s"]) or st["timeout_s"] <= 0:
                errors.append(f"{where}: 'timeout_s' must be a number > 0")
        if "note" in st and not isinstance(st["note"], str):
            errors.append(f"{where}: 'note' must be a string")
    return errors


def validate_scenario(obj, structure_ids=None):
    """Scenario shape errors plus Contract 4 errors of every "send" step."""
    errors = _scenario_shape_errors(obj)
    if not isinstance(obj, dict) or not isinstance(obj.get("steps"), list):
        return errors
    if structure_ids is None:
        structure_ids = default_structure_ids()
    for i, st in enumerate(obj["steps"], 1):
        if isinstance(st, dict) and isinstance(st.get("send"), dict):
            errs, _ = validate_command(st["send"], structure_ids)
            errors += [f"step {i}: {e}" for e in errs]
    return errors


def load_scenario(path):
    """Read a scenario file. Raises ValueError if it cannot be read or breaks the format.
    Commands inside "send" steps are not checked here (use validate_scenario)."""
    try:
        with open(path, encoding="utf-8") as f:
            obj = json.load(f)
    except OSError as e:
        raise ValueError(f"cannot read scenario {path}: {e}") from None
    except ValueError as e:
        raise ValueError(f"scenario {path} is not valid JSON: {e}") from None
    errors = _scenario_shape_errors(obj)
    if errors:
        raise ValueError(f"scenario {path}: " + "; ".join(errors))
    return obj
