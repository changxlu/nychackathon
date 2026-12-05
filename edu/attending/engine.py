"""The in-task attending: decides which overlay cards to show and when.

Pure logic, no network and no clock of its own: feed it telemetry lines
(Contract 2) and it returns the overlay commands to send (Contract 4). The
runner in runner.py connects it to Unity's WebSocket.

What it follows
- AGENTS.md Contract 4: C decides what to show, B draws it. In assessed mode
  no hints and no quiz cards appear, and only questions about controls and
  safety are answered.
- B's card rules (COMMUNICATION.md): bank cards fire on telemetry events
  (step_complete or critical_contact; one caption fires on drop), one at a
  time, ttl_s 15 to 20 for quizzes, text under 12 words, at most 4 options,
  with anchor and highlight. A card that has waited more than MAX_WAIT_S for
  its turn is dropped, so a question never arrives long after its moment.
- Answers to a learner's question are shown at once in a screen corner, beside
  any bank card, and may run longer than 12 words.
- AGENTS.md 2.6: it never states a score. Everything it shows is logged, with
  the time and the right answer, so the scorer can count hints and mark
  quizzes afterwards.

Quiz banks are data (edu/data/quiz/<task_id>.json): adding or changing a card
needs no code change.
"""
from __future__ import annotations

import json
import math
import re
from pathlib import Path

from edu.judge import unsafe_wording

SCHEMA_VERSION = 1
REPO = Path(__file__).resolve().parents[2]
KINDS = ("quiz", "hint", "label", "caption")
PRIVATE_FIELDS = ("t", "answer")           # logged for the scorer, never sent to B
MAX_WORDS = 12                             # "text under 12 words"
MAX_OPTIONS = 4
QUIZ_TTL = (15, 20)
ASSESSED_TOPICS = ("controls", "safety")   # Contract 4
ANSWER_TTL_S = 8
MAX_QUEUE = 3
MAX_WAIT_S = 12                            # a queued card older than this is dropped, not shown late
MAX_T_S = 24 * 3600                        # a `t` beyond this is not a task clock; ignored
WORD = re.compile(r"[a-z0-9'-]+")


class BankError(ValueError):
    """A quiz bank file breaks the card rules."""


def load_bank(path) -> dict:
    """Read and check one quiz bank. A missing file is an empty bank."""
    path = Path(path)
    if not path.is_file():
        return {"cards": [], "faq": []}
    try:
        bank = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, UnicodeDecodeError, json.JSONDecodeError) as err:
        raise BankError(f"quiz bank {path}: cannot be read ({err})") from None
    if not isinstance(bank, dict) or bank.get("schema_version") != SCHEMA_VERSION:
        raise BankError(f"quiz bank {path}: expected an object with schema_version {SCHEMA_VERSION}")
    cards, faq = bank.get("cards", []), bank.get("faq", [])
    if not isinstance(cards, list) or not isinstance(faq, list):
        raise BankError(f"quiz bank {path}: 'cards' and 'faq' must be lists")
    seen = set()
    for card in cards:
        where = f"quiz bank {path}: card {card.get('id') if isinstance(card, dict) else card!r}"
        if not isinstance(card, dict) or not isinstance(card.get("id"), str) or card["id"] in seen:
            raise BankError(f"{where}: needs a unique text 'id'")
        seen.add(card["id"])
        if card.get("kind") not in KINDS:
            raise BankError(f"{where}: 'kind' must be one of {KINDS}")
        if not isinstance(card.get("on"), str) or not card["on"]:
            raise BankError(f"{where}: needs 'on', the event that triggers it")
        text = card.get("text")
        if not isinstance(text, str) or not text.strip() or len(text.split()) >= MAX_WORDS:
            raise BankError(f"{where}: 'text' must be under {MAX_WORDS} words")
        ttl = card.get("ttl_s")
        if not isinstance(ttl, (int, float)) or isinstance(ttl, bool) or ttl <= 0:
            raise BankError(f"{where}: needs a positive 'ttl_s'")
        if card["kind"] == "quiz":
            options = card.get("options")
            if not (isinstance(options, list) and 2 <= len(options) <= MAX_OPTIONS and all(isinstance(o, str) for o in options)):
                raise BankError(f"{where}: a quiz needs 2 to {MAX_OPTIONS} text options")
            if type(card.get("answer")) is not int or not 0 <= card["answer"] < len(options):
                raise BankError(f"{where}: 'answer' must be the index of the right option")
            if not QUIZ_TTL[0] <= ttl <= QUIZ_TTL[1]:
                raise BankError(f"{where}: a quiz 'ttl_s' must be {QUIZ_TTL[0]} to {QUIZ_TTL[1]}")
        if not (card.get("anchor") is None or isinstance(card["anchor"], str)):
            raise BankError(f"{where}: 'anchor' must be a structure ID or null")
        highlight = card.get("highlight", [])
        if not isinstance(highlight, list) or not all(isinstance(sid, str) for sid in highlight):
            raise BankError(f"{where}: 'highlight' must be a list of structure IDs")
    for entry in faq:
        if not (isinstance(entry, dict) and isinstance(entry.get("topic"), str) and isinstance(entry.get("answer"), str)
                and isinstance(entry.get("keywords"), list) and all(isinstance(k, str) for k in entry["keywords"])):
            raise BankError(f"quiz bank {path}: each faq entry needs 'topic', 'keywords' and 'answer'")
    return {"cards": cards, "faq": faq}


RESULT_QUESTION = re.compile(r"\b(scor\w*|results?|verdict|grad\w*|passed|passing|fail\w*|certif\w*|competen\w*|"
                             r"(did|do|will|would|have|am|can|could) i (just )?pass)\b"
                             r"(?! (the|it|them|this|that|to|a|an|across|over|from|between)\b)")  # not "pass it across"
RESULT_ANSWER = "The result is worked out from the recording when the task ends. The score page shows it."


def asks_for_result(question: str) -> bool:
    """A question about the score or the verdict. Only the scorer answers those (AGENTS.md 2.6)."""
    return bool(RESULT_QUESTION.search(" ".join(str(question).lower().split())))


class FixedResponder:
    """Answers questions from the bank's own FAQ, with no network and no model.

    The offline path, and the fallback when a language model is not set up or
    fails. A model-backed responder has the same `answer` method.
    """

    def __init__(self, faq: list):
        self.faq = faq

    def answer(self, question: str, context: dict) -> dict:
        """Return {"text", "topic"}; topic is None when nothing matched."""
        if asks_for_result(question):
            return {"text": RESULT_ANSWER, "topic": None}
        words = set(WORD.findall(question.lower()))
        best, best_hits = None, 0
        for entry in self.faq:
            if context.get("mode") != "practice" and entry["topic"] not in ASSESSED_TOPICS:
                continue
            hits = len(words & {k.lower() for k in entry["keywords"]})
            if hits > best_hits:
                best, best_hits = entry, hits
        if best is not None:
            return {"text": best["answer"], "topic": best["topic"]}
        if context.get("mode") != "practice":
            return {"text": "In an assessed attempt I can only answer questions about the controls and safety.", "topic": None}
        return {"text": "I do not have an answer to that yet. Ask about the controls or the next step.", "topic": None}


class Attending:
    """One session's attending. Feed telemetry in, get overlay commands out."""

    def __init__(self, bank: dict, structure_ids=(), responder=None):
        self.cards = bank["cards"]
        self.structure_ids = set(structure_ids)
        self.fixed = FixedResponder(bank.get("faq", []))
        self.responder = responder or self.fixed
        self.header = None
        self.t = 0.0
        self.started = False
        self.ended = False
        self.steps_done = []
        self.drops = 0
        self.last_contact = None
        self.shown = set()       # card ids already shown this session
        self.queue = []          # (time queued, card) waiting for the current one to clear
        self.active = None       # {"id", "kind", "until"}
        self.answers = 0         # ids for answers to typed or spoken questions
        self.talking_since = None
        self.log = []            # every overlay_show sent, with private fields

    # -- telemetry in -------------------------------------------------------

    @property
    def mode(self):
        return (self.header or {}).get("mode")

    def feed(self, line: dict) -> list:
        """Take one telemetry object; return the commands to send to B now."""
        if not isinstance(line, dict):
            return []
        if is_header(line):
            if self.header is None:  # one Attending per session; the runner makes a new one for the next
                self.header = line
                self.log = [{"schema_version": SCHEMA_VERSION, "session_id": line["session_id"]}]
            return []
        if self.header is None:
            return []  # joined mid-session: Unity sends no header then, so stay silent
        t = line.get("t")
        if isinstance(t, (int, float)) and not isinstance(t, bool):
            try:
                t = float(t)
            except OverflowError:
                t = math.nan
            if math.isfinite(t) and 0 <= t <= MAX_T_S:
                self.t = max(self.t, t)
        commands = self._expire()
        if "event" in line and isinstance(line["event"], str):
            commands += self._on_event(line)
        elif "tool" in line:
            self.last_contact = line.get("contact") if isinstance(line.get("contact"), str) else None
        return commands

    def _on_event(self, line: dict) -> list:
        event = line["event"]
        name, _, arg = event.partition(":")
        commands = []
        if name == "task_start":
            self.started = True
        elif name == "task_end":
            self.ended = True
            self.queue.clear()
            if self.active:
                commands.append({"cmd": "overlay_clear", "id": self.active["id"]})
                self.active = None
            return commands
        elif name == "step_complete":
            self.steps_done.append(arg)
        elif name == "drop":
            self.drops += 1
        elif name == "talk_start":
            self.talking_since = self.t
        elif name == "talk_end":
            self.talking_since = None
        elif name == "overlay_answer" and self.active and line.get("id") == self.active["id"]:
            commands.append({"cmd": "overlay_clear", "id": self.active["id"]})
            self.active = None
        if self.started and not self.ended and self.mode == "practice":
            for card in self.cards:
                if card["on"] == event and card["id"] not in self.shown and all(card is not c for _, c in self.queue):
                    if len(self.queue) < MAX_QUEUE:
                        self.queue.append((self.t, card))
        return commands + self._show_next()

    def _expire(self) -> list:
        if self.active and self.t >= self.active["until"]:
            self.active = None  # B removes the card itself at ttl_s
            return self._show_next()
        return []

    def _show_next(self) -> list:
        self.queue = [(at, card) for at, card in self.queue if self.t - at <= MAX_WAIT_S]
        if self.active or not self.queue or self.ended:
            return []
        return [self._show(self.queue.pop(0)[1])]

    # -- cards out ------------------------------------------------------------

    def _show(self, card: dict) -> dict:
        """Build the command for B and record it, with private fields, in the log."""
        command = {"cmd": "overlay_show", "id": card["id"], "kind": card["kind"], "text": card["text"]}
        if card["kind"] == "quiz":
            command["options"] = list(card["options"])
        anchor = card.get("anchor")
        command["anchor"] = anchor if anchor in self.structure_ids else None
        command["highlight"] = [sid for sid in card.get("highlight", []) if sid in self.structure_ids]
        command["ttl_s"] = card["ttl_s"]
        entry = dict(command, t=round(self.t, 3))
        if card["kind"] == "quiz":
            entry["answer"] = card["answer"]
        self.log.append(entry)
        self.shown.add(card["id"])
        self.active = {"id": card["id"], "kind": card["kind"], "until": self.t + card["ttl_s"]}
        return command

    # -- questions ------------------------------------------------------------

    def context(self) -> dict:
        """What a responder may know when answering: facts counted in code
        from the telemetry so far, and nothing that is a score (AGENTS.md 2.6)."""
        header = self.header or {}
        return {
            "task_id": header.get("task_id"),
            "case_id": header.get("case_id"),
            "mode": "practice" if header.get("mode") == "practice" else "assessed",
            "elapsed_s": round(self.t, 2),
            "steps_done": list(self.steps_done),
            "drops_so_far": self.drops,
            "structure_under_tool": self.last_contact,
        }

    def ask(self, question: str, spoken: bool = False, model_reply=None) -> list:
        """Answer a learner's question with a card. Returns commands to send.

        A spoken question is already counted as an assist through B's
        `talk_start`, so its answer is a `caption`. A typed question has no
        such event, so in practice mode an answer that gives help is a `hint`,
        which the scorer counts; "I do not have an answer" is a `caption`.

        Anything but practice mode is treated as assessed: answers come from
        the fixed list only, about controls and safety, as captions, and are
        not assists (Contract 4). A model-backed responder is used in practice
        mode only, and its text is shown only if `unsafe_wording` finds
        nothing in it; otherwise, or if it fails, the fixed answer is used.
        """
        if self.header is None or self.ended or not isinstance(question, str) or not question.strip():
            return []
        practice = self.mode == "practice"
        context = self.context()
        reply = None
        if practice and not asks_for_result(question) and (model_reply is not None or self.responder is not self.fixed):
            try:
                # `model_reply` lets a caller fetch the model's answer without holding up telemetry.
                reply = model_reply if model_reply is not None else self.responder.answer(question.strip(), context)
                text = reply.get("text") if isinstance(reply, dict) else None
                if not isinstance(text, str) or not text.strip() or len(text) > 400 or unsafe_wording(text):
                    reply = None
            except Exception:  # a model outage must never stop the task
                reply = None
        if reply is None:
            reply = self.fixed.answer(question.strip(), context)
        text = str(reply.get("text", "")).strip()
        if not text:
            return []
        self.answers += 1
        helped = reply.get("topic") is not None
        kind = "hint" if practice and helped and not spoken else "caption"
        command = {"cmd": "overlay_show", "id": f"a_{self.answers:03d}", "kind": kind, "text": text,
                   "anchor": None, "highlight": [], "ttl_s": ANSWER_TTL_S}
        self.log.append(dict(command, t=round(self.t, 3)))
        return [command]

    # -- log ------------------------------------------------------------------

    def log_text(self) -> str:
        """The overlay log the scorer reads (see edu/scorer load_overlay_log)."""
        return "".join(json.dumps(entry, separators=(",", ":")) + "\n" for entry in self.log)


def is_header(line) -> bool:
    """True for a session's first line (Contract 2 header)."""
    return isinstance(line, dict) and "session_id" in line and "event" not in line and "tool" not in line


def attending_for(header: dict, quiz_dir=None, assets_dir=None, responder=None) -> Attending:
    """A fresh Attending for the session this header starts: its task's quiz
    bank and its case's structures."""
    task_id = str(header.get("task_id", ""))
    bank = load_bank(Path(quiz_dir or REPO / "edu" / "data" / "quiz") / f"{task_id}.json") \
        if re.fullmatch(r"[a-z0-9_]{1,64}", task_id) else {"cards": [], "faq": []}
    attending = Attending(bank, structures_for(header.get("case_id"), assets_dir), responder)
    attending.feed(header)
    return attending


def public(command: dict) -> dict:
    """A logged entry with the private fields removed, as sent to B."""
    return {key: value for key, value in command.items() if key not in PRIVATE_FIELDS}


def structures_for(case_id, assets_dir=None) -> list:
    """Structure IDs of a case, for anchors and highlights. Empty for case_000."""
    manifest = Path(assets_dir or REPO / "assets") / str(case_id) / "manifest.json"
    if not re.fullmatch(r"case_[0-9]{3,}", str(case_id)) or not manifest.is_file():
        return []
    try:
        data = json.loads(manifest.read_text(encoding="utf-8"))
        return [s["id"] for s in data.get("structures", []) if isinstance(s, dict) and isinstance(s.get("id"), str)]
    except (OSError, ValueError):
        return []
