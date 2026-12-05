"""Step guides and per-session card settings for the attending.

A guide is data (edu/data/guides/<task_id>.json): what to say on entering each
step, which events to correct, and the decision cards to show. The settings
say which kinds of card a session shows; every kind can be switched on or off.
"""
from __future__ import annotations

import json
from pathlib import Path

SCHEMA_VERSION = 1
REPO = Path(__file__).resolve().parents[2]
MAX_WORDS = 12
MAX_OPTIONS = 4
ROLES = ("pause", "bailout")

# Each key is one switch. `transcript` keeps the learner's spoken words (and
# the tags given to them) in the overlay log; off means neither is kept.
SETTING_KEYS = ("announce", "quiz", "hints", "labels", "captions", "pause_card", "bailout_card", "transcript")
LEVELS = {
    "guided": dict(announce=True, quiz=True, hints=True, labels=True, captions=True,
                   pause_card=True, bailout_card=True, transcript=True),
    "practice": dict(announce=False, quiz=True, hints=True, labels=False, captions=True,
                     pause_card=True, bailout_card=True, transcript=True),
    # Contract 4: no hints and no quiz cards in an assessed attempt. Decision
    # cards are drawn as quiz cards today, so they stay off here as well.
    "assessed": dict(announce=False, quiz=False, hints=False, labels=False, captions=True,
                     pause_card=False, bailout_card=False, transcript=True),
}
LOCKED_OFF_WHEN_ASSESSED = ("announce", "quiz", "hints", "labels", "pause_card", "bailout_card")


class GuideError(ValueError):
    """A guide file or a settings object is not usable."""


def settings_for(mode, level=None, overrides=None) -> dict:
    """The switches in force for a session.

    `level` is "guided" or "practice" and only matters in practice mode. An
    override that would turn help on in an assessed attempt is refused.
    """
    assessed = mode != "practice"
    if level not in (None, "guided", "practice"):
        raise GuideError("level must be guided or practice.")
    name = "assessed" if assessed else (level or "practice")
    settings = dict(LEVELS[name])
    if overrides is not None:
        if not isinstance(overrides, dict):
            raise GuideError("settings must be an object of on/off switches.")
        for key, value in overrides.items():
            if key not in SETTING_KEYS or not isinstance(value, bool):
                raise GuideError(f"Unknown or non on/off setting: {key!r}.")
            if assessed and value and key in LOCKED_OFF_WHEN_ASSESSED:
                raise GuideError(f"{key} cannot be turned on in an assessed attempt.")
            settings[key] = value
    return {"level": name, **settings}


def _short(text) -> bool:
    return isinstance(text, str) and bool(text.strip()) and len(text.split()) < MAX_WORDS


def load_guide(path, steps=None):
    """Read and check one guide. A missing file is no guide (None)."""
    path = Path(path)
    if not path.is_file():
        return None
    try:
        guide = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, UnicodeDecodeError, json.JSONDecodeError) as err:
        raise GuideError(f"guide {path}: cannot be read ({err})") from None
    if not isinstance(guide, dict) or guide.get("schema_version") != SCHEMA_VERSION:
        raise GuideError(f"guide {path}: expected an object with schema_version {SCHEMA_VERSION}")
    sources = guide.get("sources")
    if not isinstance(sources, dict) or not sources:
        raise GuideError(f"guide {path}: needs 'sources'")

    def sourced(item, where):
        named = item.get("source")
        if not isinstance(named, list) or not named or any(key not in sources for key in named):
            raise GuideError(f"guide {path}: {where} must name at least one entry of 'sources'")

    names = []
    for item in guide.get("steps", []):
        if not isinstance(item, dict) or not isinstance(item.get("step"), str) or not _short(item.get("say")):
            raise GuideError(f"guide {path}: each step needs 'step' and a 'say' under {MAX_WORDS} words")
        sourced(item, f"step {item['step']}")
        names.append(item["step"])
    if steps is not None and names != list(steps):
        raise GuideError(f"guide {path}: steps must match the task file exactly, in order")
    seen = set()
    for item in guide.get("watch", []):
        if not isinstance(item, dict) or not isinstance(item.get("id"), str) or item["id"] in seen \
                or not isinstance(item.get("on"), str) or not _short(item.get("say")):
            raise GuideError(f"guide {path}: each watch entry needs a unique 'id', 'on' and a short 'say'")
        seen.add(item["id"])
        sourced(item, f"watch {item['id']}")
    for item in guide.get("decisions", []):
        where = f"decision {item.get('id') if isinstance(item, dict) else item!r}"
        if not isinstance(item, dict) or not isinstance(item.get("id"), str) or item["id"] in seen:
            raise GuideError(f"guide {path}: {where} needs a unique 'id'")
        seen.add(item["id"])
        options, accept = item.get("options"), item.get("accept")
        if item.get("role") not in ROLES or not isinstance(item.get("on"), str) or not _short(item.get("text")):
            raise GuideError(f"guide {path}: {where} needs a role {ROLES}, 'on' and a short 'text'")
        if not (isinstance(options, list) and 2 <= len(options) <= MAX_OPTIONS and all(isinstance(o, str) for o in options)):
            raise GuideError(f"guide {path}: {where} needs 2 to {MAX_OPTIONS} text options")
        if not (isinstance(accept, list) and accept and all(type(i) is int and 0 <= i < len(options) for i in accept)):
            raise GuideError(f"guide {path}: {where} 'accept' must list option indexes")
        if not isinstance(item.get("ttl_s"), (int, float)) or isinstance(item["ttl_s"], bool) or item["ttl_s"] <= 0:
            raise GuideError(f"guide {path}: {where} needs a positive 'ttl_s'")
        sourced(item, where)
    stall = guide.get("stall")
    if stall is not None and not (isinstance(stall, dict) and isinstance(stall.get("after_s"), (int, float))
                                  and stall["after_s"] > 0 and isinstance(stall.get("during"), list)):
        raise GuideError(f"guide {path}: 'stall' needs a positive 'after_s' and a 'during' list of steps")
    return guide
