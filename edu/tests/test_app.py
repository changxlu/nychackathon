"""Web app tests. Run from the repo root:

    python -m unittest discover -s edu/tests -t .
"""
import json
import shutil
import tempfile
import threading
import unittest
import urllib.error
import urllib.request
from pathlib import Path

from edu.app.server import make_server
from edu.scorer import score_file

REPO = Path(__file__).resolve().parents[2]


class AppCase(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls._tmp = tempfile.TemporaryDirectory()
        cls.sessions = Path(cls._tmp.name) / "sessions"
        shutil.copytree(REPO / "sessions", cls.sessions)
        (cls.sessions / "broken.jsonl").write_text('{"schema_version":1,"session_id":"broken","user_id":"u",'
                                                   '"task_id":"fls_peg_transfer","case_id":"case_404","mode":"practice"}\n')
        cls.server = make_server(port=0, session_dirs=[cls.sessions], quiet=True)
        cls.base = f"http://127.0.0.1:{cls.server.server_address[1]}"
        threading.Thread(target=cls.server.serve_forever, daemon=True).start()

    @classmethod
    def tearDownClass(cls):
        cls.server.shutdown()
        cls.server.server_close()
        cls._tmp.cleanup()

    def get(self, path):
        try:
            with urllib.request.urlopen(self.base + path) as response:
                return response.status, response.headers.get("Content-Type"), response.read()
        except urllib.error.HTTPError as err:
            return err.code, err.headers.get("Content-Type"), err.read()

    def get_json(self, path):
        status, _, body = self.get(path)
        return status, json.loads(body)

    def test_report_pages_keep_practice_and_assessed_apart(self):
        status, program = self.get_json("/api/program")
        self.assertEqual(status, 200)
        cell = program["grid"]["cells"]["u_01"]["fls_peg_transfer"]
        self.assertEqual((cell["assessed"]["attempts"], cell["practice"]["attempts"]), (1, 1))
        self.assertEqual(cell["practice"]["assists"], 2)  # from the overlay log in edu/fixtures, as on the score page
        self.assertEqual(cell["assessed"]["assists"], 0)
        self.assertIn("broken.jsonl", [item["file"] for item in program["grid"]["attempts_not_scored"]])
        self.assertTrue(program["curricula"])

        status, insurer = self.get_json("/api/insurer")
        self.assertEqual((status, insurer["assessed_attempts"]), (200, 1))
        self.assertTrue(all(limit["source"] for limit in insurer["tasks"]["fls_peg_transfer"]["limits"]))
        status, kind, body = self.get("/api/insurer.md")
        self.assertEqual(status, 200)
        self.assertIn("text/markdown", kind)
        self.assertIn("Simulated training record", body.decode())
        self.assertNotIn("certif", body.decode().lower())

    def test_five_area_assessment_is_served_for_the_generated_recording(self):
        status, found = self.get_json("/api/attempts/generated_chole/areas")
        self.assertEqual(status, 200)
        self.assertEqual([a["weight"] for a in found["areas"]], [30, 30, 20, 10, 10])
        self.assertIn("Simulated", found["label"])
        self.assertEqual(found["history"][0]["session_id"], "generated_chole")
        self.assertEqual(self.get_json("/api/attempts/fake_peg/areas")[0], 422)  # no benchmark file for that task
        self.assertEqual(self.get_json("/api/attempts/nope/areas")[0], 404)
        status, attempt = self.get_json("/api/attempts/generated_chole")
        self.assertIn("not a person's attempt", attempt["note"])

    def test_skill_record(self):
        status, record = self.get_json("/api/learners/u_01")
        self.assertEqual(status, 200)
        self.assertEqual(sorted(a["session_id"] for a in record["attempts"]), ["fake_peg", "fake_peg_assessed"])
        self.assertIn("rows", record["curricula"][0])
        self.assertEqual(self.get_json("/api/learners/nobody")[0], 404)
        self.assertEqual(self.get_json("/api/learners/..%2Fx")[0], 404)

    def test_pages_and_assets_are_served(self):
        for path, kind in (("/", "text/html"), ("/static/index.html", "text/html"),
                           ("/voice", "text/html"), ("/static/voice.html", "text/html"),
                           ("/static/voice.js", "text/javascript")):
            status, content_type, body = self.get(path)
            self.assertEqual(status, 200, path)
            self.assertIn(kind, content_type)
            self.assertTrue(body)

    def test_every_screen_carries_the_training_only_notice(self):
        for path in ("/", "/voice"):
            _, _, body = self.get(path)
            self.assertIn(b"Not for clinical use", body, path)

    def test_no_wording_implies_certification(self):
        for path in ("/", "/voice", "/api/catalog"):
            text = self.get(path)[2].decode("utf-8").lower()
            for word in ("certif", "board-ready", "cleared for", "competent to"):
                self.assertNotIn(word, text, f"{word!r} in {path}")

    def test_catalog_limits_come_from_the_task_file(self):
        status, catalog = self.get_json("/api/catalog")
        self.assertEqual(status, 200)
        peg = catalog["tracks"][0]["tasks"][0]
        task = json.loads((REPO / "contracts" / "tasks" / "fls_peg_transfer.json").read_text())
        time_limit = next(limit for limit in peg["limits"] if limit["id"] == "time_s")
        self.assertEqual(time_limit["target"], task["metrics"]["time_s"]["target"])
        self.assertEqual(time_limit["max"], task["metrics"]["time_s"]["max"])
        self.assertTrue(time_limit["source"])
        self.assertNotIn("attempt_notes", catalog)
        statuses = [t["status"] for track in catalog["tracks"] for t in track["tasks"]]
        self.assertEqual(statuses.count("available"), 2)  # most tracks are marked coming soon
        chole = next(t for track in catalog["tracks"] for t in track["tasks"] if t.get("task_id") == "chole_cvs")
        # only cases that hold the cystic duct and artery; an unsourced task shows no limits
        self.assertEqual([case["case_id"] for case in chole["cases"]], ["case_001", "case_004"])
        self.assertEqual((chole["limits"], peg["cases"]), ([], []))
        # B has not verified the task on case_004: the reason travels with the case
        self.assertEqual([bool(case["untested"]) for case in chole["cases"]], [False, True])
        self.assertIn("Untested in the simulator", chole["cases"][1]["untested"])

    def test_attempt_list_matches_the_scorer(self):
        status, body = self.get_json("/api/attempts")
        self.assertEqual(status, 200)
        by_id = {a["session_id"]: a for a in body["attempts"]}
        direct = score_file(self.sessions / "fake_peg.jsonl",
                            overlay_log_path=REPO / "edu" / "fixtures" / "fake_peg.overlay.jsonl",
                            history_dir=self.sessions)
        self.assertEqual(by_id["fake_peg"]["metrics"], direct["metrics"])
        self.assertEqual(by_id["fake_peg"]["passed"], direct["pass"])
        self.assertEqual(by_id["fake_peg"]["assists"], direct["assists"])
        self.assertIs(by_id["fake_peg_assessed"]["passed"], True)

    def test_unscorable_recording_is_listed_with_its_reason(self):
        _, body = self.get_json("/api/attempts")
        broken = next(a for a in body["attempts"] if a["session_id"] == "broken")
        self.assertIn("no manifest for case", broken["error"])
        status, detail = self.get_json("/api/attempts/broken")
        self.assertEqual(status, 200)
        self.assertIn("error", detail)
        self.assertEqual(self.get("/api/attempts/broken/score")[0], 422)

    def test_attempt_detail_has_score_rows_events_and_paths(self):
        status, a = self.get_json("/api/attempts/fake_peg")
        self.assertEqual(status, 200)
        self.assertEqual(self.get_json("/api/attempts/fake_peg/score")[1], a["score"])
        self.assertEqual(list(a["score"]), ["schema_version", "session_id", "task_id", "metrics", "mode", "assists",
                                            "quiz", "pass", "entrustment_level", "flags", "feedback"])
        time_row = next(row for row in a["rows"] if row["id"] == "time_s")
        self.assertEqual(time_row["value"], a["score"]["metrics"]["time_s"])
        self.assertIs(time_row["target_met"], False)
        self.assertIs(time_row["max_met"], True)
        self.assertEqual(set(a["paths"]), {"grasper_L", "grasper_R"})
        self.assertEqual((a["start"], a["end"]), (0.0, 52.1))
        self.assertEqual([e["event"] for e in a["events"]][0], "task_start")
        self.assertTrue(a["has_overlay_log"])
        # Quiz answers arrive already marked by the scorer.
        answers = [e for e in a["events"] if e["event"] == "overlay_answer"]
        self.assertEqual([e["quiz"]["correct"] for e in answers], [True, True, False])
        self.assertEqual(sum(e["quiz"]["correct"] and e["quiz"]["counted"] for e in answers), a["score"]["quiz"]["correct"])
        self.assertNotIn("cards", a)

    def test_malformed_recording_does_not_break_the_list_or_its_neighbours(self):
        bad = self.sessions / "zz_bad.jsonl"
        bad.write_text('{"schema_version":1,"session_id":"zz_bad","user_id":"u_01","task_id":"fls_peg_transfer",'
                       '"case_id":"case_000","mode":"practice"}\n{"t":0,"event":"task_start"}\n'
                       '{"t":1,"tool":"grasper_L","pos":[0,0,0],"contact":{}}\n')
        try:
            status, body = self.get_json("/api/attempts")
            self.assertEqual(status, 200)
            by_id = {a["session_id"]: a for a in body["attempts"]}
            self.assertIn("error", by_id["zz_bad"])
            self.assertNotIn("error", by_id["fake_peg"])
            self.assertEqual(self.get("/api/attempts/fake_peg")[0], 200)
        finally:
            bad.unlink()

    def test_error_text_does_not_show_absolute_paths(self):
        _, body = self.get_json("/api/attempts")
        broken = next(a for a in body["attempts"] if a["session_id"] == "broken")
        self.assertNotIn(str(REPO), broken["error"])

    def test_links_out_of_the_session_folder_are_not_served(self):
        link = self.sessions / "linked.jsonl"
        link.symlink_to(REPO / "README.md")
        try:
            self.assertEqual(self.get("/api/attempts/linked/raw")[0], 404)
            self.assertNotIn("linked", [a["session_id"] for a in self.get_json("/api/attempts")[1]["attempts"]])
        finally:
            link.unlink()

    def test_raw_download_is_the_file_byte_for_byte(self):
        status, _, body = self.get("/api/attempts/fake_peg/raw")
        self.assertEqual(status, 200)
        self.assertEqual(body, (self.sessions / "fake_peg.jsonl").read_bytes())

    def test_voice_panel_wires_push_to_talk_to_the_contract_4_path(self):
        # The browser does capture, transcription and speech; the server side
        # is covered in test_live.py. Guard the wiring so a rebuild cannot drop it.
        js = (REPO / "edu" / "app" / "static" / "voice.js").read_text(encoding="utf-8")
        self.assertIn("/api/live", js)          # driven by the simulator's talk_start / talk_end
        self.assertIn("talking", js)
        self.assertIn("/api/ask", js)           # questions travel the same path as typed ones
        self.assertIn("spoken", js)
        self.assertIn("SpeechRecognition", js)  # the browser's own speech-to-text
        self.assertIn("speechSynthesis", js)    # answers spoken aloud, beside the caption
        html = (REPO / "edu" / "app" / "static" / "voice.html").read_text(encoding="utf-8")
        self.assertIn("/static/voice.js", html)

    def test_unknown_and_unsafe_addresses(self):
        self.assertEqual(self.get("/api/attempts/nope")[0], 404)
        self.assertEqual(self.get("/api/attempts/..%2F..%2Fx")[0], 400)
        self.assertEqual(self.get("/static/..%2Fserver.py")[0], 404)
        self.assertEqual(self.get("/static/nope.js")[0], 404)
        self.assertEqual(self.get("/static/a%00b")[0], 404)
        self.assertEqual(self.get("/nothing")[0], 404)


class Demo(unittest.TestCase):
    def test_fallback_recording_exists_and_the_replay_command_is_bs_server(self):
        from edu import demo
        self.assertTrue(demo.FALLBACK.is_file())
        command = demo.replay_command(demo.FALLBACK)
        self.assertTrue(command[1].endswith("unity/tools/replay_server.py") and Path(command[1]).is_file())
        self.assertIn("--loop", command)
        self.assertEqual(demo.session_folders("/x")[-1], Path("/x"))
        self.assertTrue(all(folder.is_dir() for folder in demo.session_folders()))


if __name__ == "__main__":
    unittest.main()
