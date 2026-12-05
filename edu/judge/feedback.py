"""AI judge: coaching text written from the computed score, never the reverse.

AGENTS.md 2.6 and 4.13: the scorer computes every number and the verdict in
code. A language model may only put the result into words. This module is the
gate that enforces it:

    coaching(score, rows, rubric, provider=None)

- With no provider it returns fixed coaching lines chosen in code from the
  rubric's `coaching` tips. This is the offline path and the fallback.
- With a provider (any function that takes a prompt and returns text) the text
  is used only if `problems(text)` finds nothing. Model text is coaching in
  words only: it may hold no numeral, no spelled-out count, no word about the
  verdict (pass, fail, success and the like) and no wording that implies an
  official assessment. The page shows the numbers and the verdict from the
  scorer beside it. Otherwise the fixed lines are returned with the reason.

The gate is a strict word filter, not a proof. It errs toward refusing text
and falling back to the fixed lines.

`edu.judge.claude.text_provider()` is the provider the web app uses when the
environment variable ANTHROPIC_API_KEY is set.
"""
from __future__ import annotations

import json
import re
import unicodedata

MAX_CHARS = 700
COUNT_WORDS = ("zero none one once single couple dozen dozens two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen "
               "seventeen eighteen nineteen twenty thirty forty fifty sixty seventy eighty ninety hundred thousand "
               "million half halve halved twice thrice double doubled triple tripled percent percentage").split()
COUNT = re.compile(r"\b(" + "|".join(COUNT_WORDS) + r")\b")
# The verdict is the scorer's and is shown by the page; model text may not speak of it at all.
VERDICT = re.compile(r"\b(pass\w*|fail\w*|flunk\w*|(un)?success\w*|made it|nailed it|"
                     r"(met|hit|missed|beat|cleared|achieved|reached) (every|all|each|the|your|both)\b|"
                     r"(within|under|over|above|below|inside|outside) (every|all|each|the|your|both) (limit|target)s?\b|"
                     r"scor\w*|exam\w*|good enough|no (error|drop|mistake|contact)s?\b)")
# Wording the product must never use about a learner (AGENTS.md 2.6, 4.13, 4.14).
OFFICIAL = re.compile(r"(certif|accredit|licen[sc]|credential|competen|qualif|proficien|privileg|entrust|official|"
                      r"\bboard\b|\bboards\b|\bcleared (to|for)\b|\bclearance\b|\babs\b|\bacgme\b|\blevel\b|\bgrade\w*|"
                      r"sign(ed)?[ -]off|real patient|patients|operating room|operate on|independent|unsupervised|"
                      r"\bready (to|for)\b|\bsafe to\b|requirement|surgeon|real (case|surgery|operation|procedure))")


def unsafe_wording(text: str) -> list:
    """Why a sentence may not be shown to a learner as model-written coaching
    or as an attending answer. Empty list: nothing found."""
    found = []
    # Fold look-alike forms (full-width letters, accents, odd spaces) so they cannot slip past the word lists.
    plain = "".join(ch for ch in unicodedata.normalize("NFKD", text) if not unicodedata.combining(ch))
    if any(ch.isalpha() and not ch.isascii() for ch in plain):
        found.append("holds letters from another alphabet, which the word lists cannot check")
    lowered = " ".join(plain.lower().split())
    if any(ch.isnumeric() for ch in text):
        found.append("holds a numeral; numbers come from the scorer, not from model text")
    hit = COUNT.search(lowered)
    if hit:
        found.append(f"spells out a count ('{hit.group(0)}')")
    hit = VERDICT.search(lowered)
    if hit:
        found.append(f"speaks of the verdict ('{hit.group(0)}'); the scorer decides it")
    hit = OFFICIAL.search(lowered)
    if hit:
        found.append(f"wording '{hit.group(0)}' implies an official assessment")
    return found


def problems(text, score: dict = None, rows: list = None) -> list:
    """Why a piece of model text may not be shown. Empty list: it may.
    `score` and `rows` are accepted for callers but not needed: no number or
    verdict is allowed in the text, whatever the score says."""
    if not isinstance(text, str) or not text.strip():
        return ["empty"]
    if len(text) > MAX_CHARS:
        return [f"longer than {MAX_CHARS} characters"]
    return unsafe_wording(text)


def fixed_lines(score: dict, rows: list, rubric: dict) -> list:
    """Coaching chosen in code: one tip per missed limit or broken rule."""
    tips, coaching = [], (rubric or {}).get("coaching", {})
    for row in rows:
        missed = row.get("target_met") is False or row.get("max_met") is False
        if missed and isinstance(coaching.get(row["id"]), str):
            tips.append(coaching[row["id"]])
    for flag in score.get("flags", []):
        code, _, arg = flag.partition(":")
        if code == "rule_broken" and isinstance(coaching.get(arg), str):
            tips.append(coaching[arg])
    if not tips and score.get("pass") is True:
        tips.append("Nothing was missed on this attempt. Repeat it to make the result consistent.")
    return tips


def prompt_for(score: dict, rows: list, rubric: dict) -> str:
    """The whole brief for a model: the computed result and the rules."""
    facts = {
        "task_id": score.get("task_id"), "mode": score.get("mode"), "pass": score.get("pass"),
        "measures": [{key: row.get(key) for key in ("label", "display", "unit", "target", "target_met", "max", "max_met")}
                     for row in rows],
        "assists": score.get("assists"), "quiz": score.get("quiz"), "flags": score.get("flags"),
        "scorer_feedback": score.get("feedback"), "coaching_tips": (rubric or {}).get("coaching", {}),
    }
    return (
        "You are a surgical attending giving feedback on one SIMULATED training attempt.\n"
        "Write two or three short sentences of coaching for the learner.\n"
        "Rules you must follow:\n"
        "- Write no numbers at all, in digits or in words. That includes one, once, single, both is fine, "
        "no 'one hand' (say 'a hand'), no 'three criteria' (say 'the criteria'). The page shows the measured numbers.\n"
        "- Do not mention the result or how many errors there were: no pass, fail, success, score, target or limit, "
        "and never 'no drops' or 'no errors'. The page shows it.\n"
        "- Do not say or imply the learner is certified, licensed, cleared, competent, qualified or ready to operate.\n"
        "- Coach on technique only. Plain words, second person, no lists. Say 'transfer', not 'pass', for handing over an object.\n\n"
        "Result:\n" + json.dumps(facts, indent=1)
    )


def coaching(score: dict, rows: list, rubric: dict, provider=None) -> dict:
    """Return {"lines", "source", "rejected"}.

    `source` is "model" when the provider's text passed the gate, otherwise
    "fixed". `rejected` lists why model text was not used (empty if none was
    asked for or it passed).
    """
    fallback = fixed_lines(score, rows, rubric)
    if provider is None:
        return {"lines": fallback, "source": "fixed", "rejected": []}
    try:
        text = provider(prompt_for(score, rows, rubric))
    except Exception as err:  # a model outage must never block the score page
        return {"lines": fallback, "source": "fixed", "rejected": [f"provider failed: {type(err).__name__}"]}
    found = problems(text, score, rows)
    if found:
        return {"lines": fallback, "source": "fixed", "rejected": found}
    return {"lines": [text.strip()], "source": "model", "rejected": []}
