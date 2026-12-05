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
needs no code change. A step guide (edu/data/guides/<task_id>.json) adds step
announcements, corrections and decision cards; see guide.py. Which kinds of
card a session shows is a set of on/off switches, written into the log's first
line so a score can be read with the help that was available.

A bank card may also fire on what the learner just did or said: `wrong:<card
id>` after a wrong answer to that card, `tag:<tag>` after a spoken sentence
that earned that tag (tags.py).
"""
from __future__ import annotations

import json
from datetime import datetime, timezone
import math
import re
from pathlib import Path

from edu.judge import unsafe_wording

from .guide import GuideError, load_guide, settings_for
from .tags import only_known, rule_tags

SCHEMA_VERSION = 1
REPO = Path(__file__).resolve().parents[2]
KINDS = ("quiz", "hint", "label", "caption")
PRIVATE_FIELDS = ("t", "answer", "role", "accept", "source")  # logged for the scorer, never sent to B
MAX_WORDS = 12                             # "text under 12 words"
MAX_OPTIONS = 4
QUIZ_TTL = (15, 20)
ASSESSED_TOPICS = ("controls", "safety")   # Contract 4
ANSWER_TTL_S = 8
MAX_QUEUE = 3
MAX_WAIT_S = 12                            # a queued card older than this is dropped, not shown late
MAX_T_S = 24 * 3600                        # a `t` beyond this is not a task clock; ignored
WORD = re.compile(r"[a-z0-9'-]+")
GUIDE_TTL_S = 8
SWITCH_FOR_KIND = {"quiz": "quiz", "hint": "hints", "label": "labels", "caption": "captions"}
ORDINALS = ("first", "second", "third", "fourth")
FILLER = frozenset("the a an of to and or is it i my we that this all yes no not".split())


def match_option(text, options):
    """Which option a spoken answer means, or None when it is not clear.

    Counts the words the answer shares with each option, ignoring words that
    appear in every option; "the second one" picks by position. A tie is None.
    """
    words = set(WORD.findall(str(text).lower()))
    for index, name in enumerate(ORDINALS[:len(options)]):
        if name in words or f"option {index + 1}" in " ".join(str(text).lower().split()):
            return index
    sets = [set(WORD.findall(option.lower())) - FILLER for option in options]
    shared = set.intersection(*sets) if sets else set()
    hits = [len(words & (own - shared)) for own in sets]
    best = max(hits, default=0)
    return hits.index(best) if best and hits.count(best) == 1 else None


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

    def __init__(self, bank: dict, structure_ids=(), responder=None, guide=None, level=None, overrides=None,
                 started_at=None):
        self.started_at = started_at  # ISO time saved with the attempt; the clock is read when the header arrives
        self.cards = bank["cards"]
        self.guide = guide
        self.level, self.overrides = level, overrides
        self.settings = settings_for("practice")  # replaced when the header names the mode
        self.guide_cards = _guide_cards(guide)
        self.progress_t = 0.0    # when the last step was completed, for the stall check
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
                try:
                    self.settings = settings_for(line.get("mode"), self.level, self.overrides)
                except GuideError:  # a setting the mode does not allow: fall back to the mode's own
                    self.settings = settings_for(line.get("mode"))
                self.log = [{"schema_version": SCHEMA_VERSION, "session_id": line["session_id"],
                             "settings": dict(self.settings),
                             # Wall-clock start, kept by C: telemetry has none, and the 30 and
                             # 90 day re-tests are counted from saved times, never file dates.
                             "at": self.started_at or datetime.now(timezone.utc).isoformat(timespec="seconds")}]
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
        else:
            if "tool" in line:
                self.last_contact = line.get("contact") if isinstance(line.get("contact"), str) else None
            commands += self._check_stall()
        return commands

    def _on_event(self, line: dict) -> list:
        event = line["event"]
        name, _, arg = event.partition(":")
        commands = []
        fired = [event]
        if name == "task_start":
            self.started = True
            self.progress_t = self.t
        elif name == "task_end":
            self.ended = True
            self.queue.clear()
            if self.active:
                commands.append({"cmd": "overlay_clear", "id": self.active["id"]})
                self.active = None
            return commands
        elif name == "step_complete":
            self.steps_done.append(arg)
            self.progress_t = self.t
        elif name == "drop":
            self.drops += 1
        elif name == "talk_start":
            self.talking_since = self.t
        elif name == "talk_end":
            self.talking_since = None
        elif name == "overlay_answer" and self.active and line.get("id") == self.active["id"]:
            if _is_wrong(self.active.get("card"), line.get("choice")):
                fired.append(f"wrong:{self.active['id']}")
            commands.append({"cmd": "overlay_clear", "id": self.active["id"]})
            self.active = None
        for pseudo in fired:
            self._fire(pseudo)
        return commands + self._show_next()

    def _fire(self, event: str) -> None:
        """Queue every card this event (or pseudo-event) triggers and the settings allow."""
        if not (self.started and not self.ended and self.mode == "practice"):
            return
        replaced = {cid for card in self.guide_cards if card["on"] == event and self.settings.get(card["switch"])
                    for cid in card.get("replaces", [])}
        for card in self.guide_cards + self.cards:
            switch = card.get("switch") or SWITCH_FOR_KIND[card["kind"]]
            if card["on"] != event or not self.settings.get(switch) or card["id"] in replaced:
                continue
            if card["id"] not in self.shown and all(card is not c for _, c in self.queue) and len(self.queue) < MAX_QUEUE:
                self.queue.append((self.t, card))

    def _check_stall(self) -> list:
        """The bail-out decision: no step completed for a while during the dissection."""
        stall = (self.guide or {}).get("stall")
        if not stall or not self.started or self.ended:
            return []
        todo = [item["step"] for item in self.guide.get("steps", []) if item["step"] not in self.steps_done]
        if todo and todo[0] in stall["during"] and self.t - self.progress_t >= stall["after_s"]:
            self.progress_t = self.t  # ask once per stall, not on every pose line
            self._fire("stall")
            return self._show_next()
        return []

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
        for key in ("role", "accept", "source"):  # guide cards: what kind of decision, which picks are sound, and why
            if card.get(key) is not None:
                entry[key] = card[key]
        self.log.append(entry)
        self.shown.add(card["id"])
        self.active = {"id": card["id"], "kind": card["kind"], "until": self.t + card["ttl_s"], "card": card}
        return command

    # -- spoken words -----------------------------------------------------------

    def heard(self, text: str, tags=None) -> list:
        """The learner said `text` aloud. If a card with options is showing and
        the words pick one of them, that is their answer: the card clears and
        a wrong pick can trigger a follow-up. Returns the commands to send, or
        None when the words were not an answer (the caller treats them as a
        question).

        With the `transcript` switch on, the words and their tags go into the
        log; tags come from the fixed rules plus any from `tags` that are on
        the closed list. With it off, only the pick is kept.
        """
        if self.header is None or self.ended or not isinstance(text, str) or not text.strip():
            return None
        card = (self.active or {}).get("card")
        options = card.get("options") if card else None
        choice = match_option(text, options) if options else None
        said = {"card": card["id"] if card and choice is not None else None, "choice": choice}
        found = []
        if self.settings.get("transcript"):
            found = only_known(rule_tags(text) + list(tags or []))
            said.update(tags=found, text=text.strip()[:500])
        if choice is not None or self.settings.get("transcript"):
            self.log.append({"t": round(self.t, 3), "said": said})
        for tag in found:
            self._fire(f"tag:{tag}")
        if choice is None:
            return None
        commands = [{"cmd": "overlay_clear", "id": card["id"]}]
        self.active = None
        if _is_wrong(card, choice):
            self._fire(f"wrong:{card['id']}")
        return commands + self._show_next()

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

    def ask(self, question: str, spoken: bool = False, model_reply=None, tags=None) -> list:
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
        if spoken:
            answered = self.heard(question, tags)
            if answered is not None:
                return answered  # the words answered the card on screen; nothing to look up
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
        return [command] + self._show_next()  # a follow-up the spoken words triggered, if any

    # -- log ------------------------------------------------------------------

    def log_text(self) -> str:
        """The overlay log the scorer reads (see edu/scorer load_overlay_log)."""
        return "".join(json.dumps(entry, separators=(",", ":")) + "\n" for entry in self.log)


def is_header(line) -> bool:
    """True for a session's first line (Contract 2 header)."""
    return isinstance(line, dict) and "session_id" in line and "event" not in line and "tool" not in line


def _is_wrong(card, choice) -> bool:
    """A recorded pick that is not the card's answer (or, on a decision, not one of the sound picks)."""
    if not card or card.get("kind") != "quiz" or type(choice) is not int:
        return False
    return choice not in card["accept"] if card.get("accept") else choice != card.get("answer")


def _guide_cards(guide) -> list:
    """The guide as cards the queue understands, each with the switch that enables it.
    Order matters when several fire on one event: decision, then the next step, then corrections."""
    if not guide:
        return []
    cards = []
    for item in guide.get("decisions", []):
        cards.append({"id": item["id"], "kind": "quiz", "on": item["on"], "text": item["text"],
                      "options": item["options"], "answer": item["accept"][0], "accept": item["accept"],
                      "role": item["role"], "ttl_s": item["ttl_s"], "anchor": item.get("anchor"),
                      "highlight": item.get("highlight", []), "source": item["source"],
                      "replaces": item.get("replaces", []), "switch": f"{item['role']}_card"})
    previous = "task_start"
    for item in guide.get("steps", []):
        cards.append({"id": f"g_{item['step']}", "kind": "hint", "on": previous, "text": item["say"],
                      "ttl_s": GUIDE_TTL_S, "source": item["source"], "switch": "announce"})
        previous = f"step_complete:{item['step']}"
    for item in guide.get("watch", []):
        cards.append({"id": item["id"], "kind": "hint", "on": item["on"], "text": item["say"],
                      "ttl_s": GUIDE_TTL_S, "source": item["source"], "switch": "hints"})
    return cards


def attending_for(header: dict, quiz_dir=None, assets_dir=None, responder=None, guide_dir=None,
                  level=None, overrides=None, started_at=None) -> Attending:
    """A fresh Attending for the session this header starts: its task's quiz
    bank and step guide, its case's structures, and the card switches asked for."""
    task_id = str(header.get("task_id", ""))
    plain = bool(re.fullmatch(r"[a-z0-9_]{1,64}", task_id))
    bank = load_bank(Path(quiz_dir or REPO / "edu" / "data" / "quiz") / f"{task_id}.json") \
        if plain else {"cards": [], "faq": []}
    try:
        guide = load_guide(Path(guide_dir or REPO / "edu" / "data" / "guides") / f"{task_id}.json") if plain else None
    except GuideError as err:
        raise BankError(str(err)) from None
    attending = Attending(bank, structures_for(header.get("case_id"), assets_dir), responder,
                          guide=guide, level=level, overrides=overrides, started_at=started_at)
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
