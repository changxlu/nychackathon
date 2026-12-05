"""Tags for what a learner says aloud.

A closed list. Each spoken sentence gets zero or more tags; code counts the
tags, and the tags are saved in the overlay log so the count can be redone
(AGENTS.md 2.6). The rules below are the fixed, offline tagger. A language
model may add tags, but only from this list (see `only_known`).
"""
from __future__ import annotations

import re

TAGS = {
    "names_structure": "Names an anatomical structure aloud.",
    "confirms_criteria": "States one or more critical-view criteria as met.",
    "announces_pause": "Announces a stop or pause before clipping or cutting.",
    "asks_for_help": "Asks for help or a second opinion.",
    "states_plan": "Says what they are about to do.",
    "reports_problem": "Reports bleeding, poor view or unclear anatomy.",
}

_RULES = {
    "names_structure": r"\b(cystic (duct|artery|plate)|common bile duct|bile duct|hepatic (duct|artery)|gallbladder|"
                       r"liver|triangle|duodenum|infundibulum|fundus)\b",
    "confirms_criteria": r"\b(two structures|only two|triangle is (clear|cleared)|lower third|cystic plate is|"
                         r"all three|criteria (are )?met|critical view)\b",
    "announces_pause": r"\b(pause|pausing|stop(ping)?|time ?out|hold on|before (i|we) clip)\b",
    "asks_for_help": r"\b(help|second (surgeon|opinion)|call (the|my|an) (attending|consultant|senior)|"
                     r"can (you|someone) (look|check))\b",
    "states_plan": r"\b(i('m| am) going to|i will|i'll|next i|my plan|about to|let me)\b",
    "reports_problem": r"\b(bleed\w*|can(no|')t see|cannot see|unclear|not sure|inflam\w*|scarr\w*|stuck|adhesion\w*)\b",
}
_COMPILED = {tag: re.compile(rule) for tag, rule in _RULES.items()}


def rule_tags(text) -> list:
    """Tags found by fixed word rules. Same words in, same tags out."""
    flat = " ".join(str(text).lower().split())
    return [tag for tag in TAGS if _COMPILED[tag].search(flat)]


def only_known(tags) -> list:
    """Keep tags from the closed list, in list order, once each."""
    given = set(tag for tag in tags if isinstance(tag, str)) if isinstance(tags, (list, tuple, set)) else set()
    return [tag for tag in TAGS if tag in given]
