"""Claude as the text provider for the judge and the attending.

Standard library only. The key is read from the environment variable
ANTHROPIC_API_KEY when a call is made and is never written anywhere. With no
key, `text_provider()` and `responder()` return None and the fixed coaching
lines and fixed answers are used, exactly as before.

Model text never reaches a learner unchecked: `edu.judge.feedback.coaching`
and `Attending.ask` both run it through the word filter and fall back to the
fixed text if it holds a number, a verdict or official-sounding wording
(AGENTS.md 2.6, 4.13).

    EDU_MODEL          model id (default below)
    EDU_MODEL_TIMEOUT  seconds to wait for a reply (default 12)
"""
from __future__ import annotations

import json
import os
import urllib.request

API_URL = "https://api.anthropic.com/v1/messages"
API_VERSION = "2023-06-01"
DEFAULT_MODEL = "claude-haiku-4-5-20251001"  # small and quick: the attending answers during a task

ATTENDING_SYSTEM = (
    "You are a surgical attending coaching a trainee during one SIMULATED practice task. "
    "Answer the trainee's question in one or two short plain sentences, under forty words, second person. "
    "Rules: write no numbers at all, in digits or in words: never one, once or single "
    "(say 'a grasper', 'a hand', 'the criteria', 'both'). "
    "Do not say how the trainee is scoring. Never use the words pass, fail, success, score, target, exam or level in any sense: "
    "say 'hand over' or 'transfer' for moving an object between instruments. "
    "Say 'pegboard', never 'board'. Do not say or imply the trainee is certified, cleared, competent, "
    "qualified or ready to operate. This is training only: never give advice about a real patient. "
    "If the question is not about this task, the anatomy shown, the instruments or the controls, say you can "
    "only help with the task. Use the context and the reference answers you are given; do not invent facts "
    "about what the trainee did."
)


def have_key() -> bool:
    return bool(os.environ.get("ANTHROPIC_API_KEY", "").strip())


def complete(prompt: str, system: str = None, max_tokens: int = 300, opener=urllib.request.urlopen) -> str:
    """One Messages API call. Returns the reply text; raises on any failure."""
    body = {"model": os.environ.get("EDU_MODEL") or DEFAULT_MODEL, "max_tokens": max_tokens,
            "messages": [{"role": "user", "content": prompt}]}
    if system:
        body["system"] = system
    request = urllib.request.Request(API_URL, data=json.dumps(body).encode("utf-8"), method="POST", headers={
        "x-api-key": os.environ["ANTHROPIC_API_KEY"].strip(), "anthropic-version": API_VERSION,
        "content-type": "application/json"})
    timeout = float(os.environ.get("EDU_MODEL_TIMEOUT") or 12)
    try:
        with opener(request, timeout=timeout) as response:
            reply = json.loads(response.read())
    except Exception as err:
        # Never let the request, and so the key in its headers, travel inside an exception.
        raise RuntimeError(f"model call failed ({type(err).__name__})") from None
    parts = [part.get("text", "") for part in reply.get("content", []) if isinstance(part, dict) and part.get("type") == "text"]
    text = "".join(parts).strip()
    if not text:
        raise RuntimeError("model returned no text")
    return text


def text_provider(opener=urllib.request.urlopen):
    """A `provider` for edu.judge.feedback.coaching, or None when no key is set."""
    if not have_key():
        return None
    return lambda prompt: complete(prompt, opener=opener)


class ClaudeResponder:
    """Model-backed answers for the attending. Same `answer` method as FixedResponder."""

    def __init__(self, faq=(), opener=urllib.request.urlopen):
        self.faq, self.opener = list(faq), opener

    def answer(self, question: str, context: dict) -> dict:
        reference = [{"topic": entry.get("topic"), "answer": entry.get("answer")} for entry in self.faq]
        prompt = ("Context, counted in code from the task so far:\n" + json.dumps(context) +
                  "\n\nReference answers written by the course authors:\n" + json.dumps(reference) +
                  "\n\nThe trainee asks: " + question[:500])
        return {"text": complete(prompt, ATTENDING_SYSTEM, max_tokens=120, opener=self.opener), "topic": "model"}


TAG_SYSTEM = (
    "You label one sentence a surgical trainee said aloud during a SIMULATED task. "
    "Reply with a JSON list holding zero or more of the tag names you are given, and nothing else. "
    "Use a tag only when the sentence clearly does what the tag describes."
)


def tag_words(text: str, opener=urllib.request.urlopen):
    """Tags a model gives to one spoken sentence, or None with no key.

    The reply is cut down to the closed list in edu/attending/tags.py, so the
    model can only choose among labels; code does the counting."""
    if not have_key():
        return None
    from edu.attending.tags import TAGS, only_known
    prompt = "Tags:\n" + json.dumps(TAGS) + "\n\nSentence: " + json.dumps(text[:500])
    reply = complete(prompt, TAG_SYSTEM, max_tokens=60, opener=opener)
    try:
        return only_known(json.loads(reply[reply.index("["):reply.rindex("]") + 1]))
    except ValueError:
        return []


def responder(faq=(), opener=urllib.request.urlopen):
    """A ClaudeResponder, or None when no key is set."""
    return ClaudeResponder(faq, opener) if have_key() else None
