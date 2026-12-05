"""Claude wiring: request shape, no key means fixed text, and model text is always filtered."""
import io
import json
import os
import unittest
from unittest import mock

from edu.attending.engine import Attending
from edu.attending.engine import RESULT_ANSWER
from edu.judge import claude
from edu.judge.feedback import coaching

HEADER = {"schema_version": 1, "session_id": "s_1", "user_id": "u_01", "task_id": "fls_peg_transfer",
          "case_id": "case_000", "mode": "practice"}
BANK = {"cards": [], "faq": [{"topic": "controls", "keywords": ["grasp"], "answer": "Squeeze the trigger to close the jaws."}]}


def fake_api(text, seen=None):
    def opener(request, timeout=None):
        if seen is not None:
            seen.append((request, timeout))
        return io.BytesIO(json.dumps({"content": [{"type": "text", "text": text}]}).encode())
    return opener


class Provider(unittest.TestCase):
    def test_no_key_means_no_provider(self):
        with mock.patch.dict(os.environ, {}, clear=True):
            self.assertIsNone(claude.text_provider())
            self.assertIsNone(claude.responder())

    def test_request_shape(self):
        seen = []
        with mock.patch.dict(os.environ, {"ANTHROPIC_API_KEY": "k-test", "EDU_MODEL": "m-test"}, clear=True):
            self.assertEqual(claude.text_provider(fake_api(" Keep the tips in view. ", seen))("brief"), "Keep the tips in view.")
        request, timeout = seen[0]
        self.assertEqual(request.full_url, "https://api.anthropic.com/v1/messages")
        self.assertEqual(request.get_header("X-api-key"), "k-test")
        self.assertEqual(request.get_header("Anthropic-version"), "2023-06-01")
        body = json.loads(request.data)
        self.assertEqual((body["model"], body["messages"]), ("m-test", [{"role": "user", "content": "brief"}]))
        self.assertGreater(timeout, 0)

    def test_failure_does_not_carry_the_key(self):
        def broken(request, timeout=None):
            raise OSError(f"cannot reach host with {request.get_header('X-api-key')}")
        with mock.patch.dict(os.environ, {"ANTHROPIC_API_KEY": "k-secret"}, clear=True):
            with self.assertRaises(RuntimeError) as caught:
                claude.complete("brief", opener=broken)
        self.assertNotIn("k-secret", str(caught.exception))
        self.assertIsNone(caught.exception.__cause__)


class Gate(unittest.TestCase):
    SCORE = {"task_id": "fls_peg_transfer", "mode": "practice", "pass": False, "flags": [], "feedback": []}

    def judged(self, text):
        with mock.patch.dict(os.environ, {"ANTHROPIC_API_KEY": "k"}, clear=True):
            return coaching(self.SCORE, [], {"coaching": {}}, claude.text_provider(fake_api(text)))

    def test_clean_model_text_is_used(self):
        self.assertEqual(self.judged("Keep both tips in view as you hand over the object.")["source"], "model")

    def test_numbers_verdicts_and_official_wording_are_refused(self):
        for text in ["You took 52 seconds.", "You passed, well done.", "You are now competent to operate."]:
            self.assertEqual(self.judged(text)["source"], "fixed", text)


class AttendingAnswers(unittest.TestCase):
    def attending(self, mode="practice"):
        attending = Attending(BANK)
        attending.feed(dict(HEADER, mode=mode))
        attending.feed({"t": 0, "event": "task_start"})
        return attending

    def test_model_reply_is_shown_as_a_hint_in_practice(self):
        out = self.attending().ask("where do I look?", model_reply={"text": "Watch the tip of the left grasper.", "topic": "model"})
        self.assertEqual((out[0]["kind"], out[0]["text"]), ("hint", "Watch the tip of the left grasper."))

    def test_unsafe_model_reply_falls_back_to_the_fixed_answer(self):
        out = self.attending().ask("how do I grasp?", model_reply={"text": "You will pass in 40 seconds.", "topic": "model"})
        self.assertEqual(out[0]["text"], "Squeeze the trigger to close the jaws.")

    def test_a_question_about_the_result_is_never_answered_as_help(self):
        for mode in ("practice", "assessed"):
            for question in ("Did I pass?", "What is my score?", "Am I failing?", "how do I grasp to get a better grade"):
                out = self.attending(mode).ask(question, model_reply={"text": "Watch the left grasper.", "topic": "model"})
                self.assertEqual((out[0]["kind"], out[0]["text"]), ("caption", RESULT_ANSWER), question)
        out = self.attending().ask("how do I pass the object across?", model_reply={"text": "Meet in the middle.", "topic": "model"})
        self.assertEqual(out[0]["text"], "Meet in the middle.")  # "pass" as in hand over is still coaching

    def test_assessed_mode_never_uses_the_model(self):
        out = self.attending("assessed").ask("where do I look?", model_reply={"text": "Watch the left grasper.", "topic": "model"})
        self.assertNotIn("Watch the left grasper.", out[0]["text"])

    def test_responder_sends_context_and_faq(self):
        seen = []
        with mock.patch.dict(os.environ, {"ANTHROPIC_API_KEY": "k"}, clear=True):
            reply = claude.responder(BANK["faq"], fake_api("Close the jaws gently.", seen)).answer("how?", {"mode": "practice"})
        self.assertEqual(reply, {"text": "Close the jaws gently.", "topic": "model"})
        body = json.loads(seen[0][0].data)
        self.assertIn("Squeeze the trigger", body["messages"][0]["content"])
        self.assertIn("no numbers", body["system"])


if __name__ == "__main__":
    unittest.main()
