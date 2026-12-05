"""Tests for the telemetry tools in unity/tools. Run from the repo root:

    python3 -m unittest discover -s unity/tools/tests -v

Standard library + websockets only. The replay server tests start real subprocesses on
127.0.0.1 with a port picked by the OS (never 8765).
"""
import asyncio
import json
import os
import queue
import re
import signal
import subprocess
import sys
import tempfile
import threading
import time
import unittest
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[1]
REPO_ROOT = TOOLS.parents[1]
sys.path.insert(0, str(TOOLS))

import gen_peg_session as gen  # noqa: E402
import replay_server  # noqa: E402
import validate_session as vs  # noqa: E402

from websockets.asyncio.client import connect  # noqa: E402

SAMPLE = TOOLS / "samples" / "s_sample_peg.jsonl"
SCHEMA = REPO_ROOT / "contracts" / "telemetry.schema.json"

# Contract 3 and Contract 1 examples from AGENTS.md section 3.
TASK_PEG = {
    "schema_version": 1, "task_id": "fls_peg_transfer",
    "steps": ["transfer_out", "transfer_back"],
    "metrics": {"time_s": {"target": 48, "max": 300, "source": "FLS manual skills guidelines; UW curriculum goal"},
                "drops": {"max": 0, "source": "same"},
                "path_m": {}, "critical_contacts": {"max": 0}},
}
TASK_CHOLE = {"schema_version": 1, "task_id": "chole_cvs", "steps": ["expose_triangle", "clip_duct"], "metrics": {}}
MANIFEST = {
    "schema_version": 1, "case_id": "case_001", "source": "TCIA <collection>", "modality": "CT",
    "structures": [
        {"id": "gallbladder", "mesh": "gallbladder.glb", "critical": False, "tissue": "soft", "origin": "auto"},
        {"id": "cystic_duct", "mesh": "cystic_duct.glb", "critical": True, "tissue": "duct", "origin": "hand_modeled"}],
}
# Contract 4 examples.
QUIZ = {"cmd": "overlay_show", "id": "q_014", "kind": "quiz", "text": "Which structure is this?",
        "options": ["cystic duct", "common bile duct", "cystic artery"],
        "anchor": "cystic_duct", "highlight": ["cystic_duct"], "ttl_s": 20}
CAPTION = {"cmd": "overlay_show", "id": "c_015", "kind": "caption",
           "text": "Retract the fundus up and to the right.", "ttl_s": 6}


# ---- builders for small sessions ----------------------------------------------------------

def header(**over):
    h = {"schema_version": 1, "session_id": "s_0001", "user_id": "u_01",
         "task_id": "fls_peg_transfer", "case_id": "case_000", "mode": "practice"}
    h.update(over)
    return h


def pose(t, tool="grasper_L", **over):
    p = {"t": t, "tool": tool, "pos": [0.01, 0.12, -0.03], "rot": [0, 0, 0, 1],
         "jaw": 0.8, "contact": None, "force": None}
    p.update(over)
    return p


def event(t, name, **extra):
    return {"t": t, "event": name, **extra}


def good_session(frames=30, hz=30.0, steps=True, **header_over):
    """Header, task_start, `frames` pose frames for both graspers, both steps, task_end.
    Line numbers: 1 header, 2 task_start, 3 first grasper_L pose, 4 first grasper_R pose, ..."""
    objs = [header(**header_over), event(0.0, "task_start")]
    for i in range(frames):
        t = round(i / hz, 4)
        objs.append(pose(t, "grasper_L"))
        objs.append(pose(t, "grasper_R"))
        if steps and i == frames // 2:
            objs.append(event(t, "step_complete:transfer_out"))
    end = round((frames - 1) / hz, 4)
    if steps:
        objs.append(event(end, "step_complete:transfer_back"))
    objs.append(event(end, "task_end"))
    return objs


def chole_session():
    return good_session(steps=False, task_id="chole_cvs", case_id="case_001")


def dump(objs):
    return [o if isinstance(o, (str, bytes)) else json.dumps(o, separators=(",", ":")) for o in objs]


def index_of(objs, name):
    return next(i for i, o in enumerate(objs) if isinstance(o, dict) and o.get("event") == name)


def insert_before_end(objs, obj):
    """Insert an event/pose just before task_end, stamped with task_end's t. Returns its line number."""
    i = index_of(objs, "task_end")
    objs.insert(i, dict(obj, t=objs[i]["t"]))
    return i + 1


class TempFiles(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls._tmp = tempfile.TemporaryDirectory()
        cls.dir = Path(cls._tmp.name)
        cls.task_peg = cls.write_json("fls_peg_transfer.json", TASK_PEG)
        cls.task_chole = cls.write_json("chole_cvs.json", TASK_CHOLE)
        cls.manifest = cls.write_json("manifest.json", MANIFEST)

    @classmethod
    def tearDownClass(cls):
        cls._tmp.cleanup()

    @classmethod
    def write_json(cls, name, obj):
        path = cls.dir / name
        path.write_text(json.dumps(obj), encoding="utf-8")
        return str(path)

    def write_session(self, name, objs):
        path = self.dir / name
        path.write_bytes(("\n".join(dump(objs)) + "\n").encode("utf-8"))
        return str(path)

    def assertValid(self, objs, **options):
        v = vs.validate_lines(dump(objs), **options)
        self.assertEqual(v.errors, [])
        return v

    def assertFails(self, objs, text, line=None, **options):
        """Validation must fail with an error containing `text` (on 1-based `line` if given)."""
        v = vs.validate_lines(dump(objs), **options)
        hits = [(ln, msg) for ln, msg in v.errors if text in msg]
        self.assertTrue(hits, f"no error containing {text!r}; errors: {v.errors}; warnings: {v.warnings}")
        if line is not None:
            self.assertIn(line, [ln for ln, _ in hits], hits)
        return v


# ---- the committed sample -------------------------------------------------------------------

class SampleTests(TempFiles):
    def test_sample_is_what_the_generator_writes(self):
        self.assertTrue(SAMPLE.is_file(), f"missing {SAMPLE}")
        expected = ("\n".join(gen.generate_lines()) + "\n").encode("utf-8")
        self.assertEqual(SAMPLE.read_bytes(), expected,
                         "sample is stale: rerun gen_peg_session.py --out unity/tools/samples/s_sample_peg.jsonl")

    def test_generator_is_deterministic(self):
        self.assertEqual(gen.generate_lines(seed=7), gen.generate_lines(seed=7))
        self.assertNotEqual(gen.generate_lines(seed=7), gen.generate_lines(seed=8))

    def test_generator_cli(self):
        out = self.dir / "s_cli.jsonl"
        proc = subprocess.run([sys.executable, str(TOOLS / "gen_peg_session.py"), "--out", str(out), "--seed", "3",
                               "--mode", "assessed", "--session-id", "s_cli", "--user-id", "u_77"],
                              capture_output=True, text=True, timeout=60)
        self.assertEqual(proc.returncode, 0, proc.stderr)
        self.assertEqual(out.read_text(encoding="utf-8").splitlines(), gen.generate_lines(3, "assessed", "s_cli", "u_77"))

    def test_sample_passes_validation(self):
        v = vs.validate_file(str(SAMPLE), task_files=[self.task_peg], strict=True)
        self.assertEqual(v.errors, [])
        self.assertEqual(v.warnings, [])
        self.assertEqual(v.header, {"schema_version": 1, "session_id": "s_sample_peg", "user_id": "u_01",
                                    "task_id": "fls_peg_transfer", "case_id": "case_000", "mode": "practice"})
        self.assertTrue(50.0 <= v.duration <= 65.0, v.duration)
        self.assertEqual(v.events, {"task_start": 1, "drop": 1, "talk_start": 1, "talk_end": 1, "overlay_answer": 1,
                                    "step_complete:transfer_out": 1, "step_complete:transfer_back": 1, "task_end": 1})
        self.assertEqual(v.counts["event"], 8)
        self.assertGreater(v.counts["pose"], 3000)

    def test_assessed_sample_has_no_quiz_answer_and_passes(self):
        lines = gen.generate_lines(seed=5, mode="assessed")
        self.assertFalse(any("overlay_answer" in line for line in lines))
        v = vs.validate_lines(lines, strict=True)
        self.assertEqual(v.errors, [])

    def test_sample_content(self):
        rows = [json.loads(line) for line in SAMPLE.read_text(encoding="utf-8").splitlines()]
        self.assertEqual(rows[1], {"t": 0.0, "event": "task_start"})
        self.assertEqual(rows[-1]["event"], "task_end")
        poses = [r for r in rows if "pos" in r]
        self.assertTrue(all(r["contact"] is None and r["force"] is None for r in poses))
        for tool, sign in (("grasper_L", -1), ("grasper_R", 1)):
            mine = [r for r in poses if r["tool"] == tool]
            times = [r["t"] for r in mine]
            self.assertAlmostEqual((len(times) - 1) / (times[-1] - times[0]), 30.0, delta=0.1)
            jaws = [r["jaw"] for r in mine]
            self.assertTrue(all(0.0 <= j <= 1.0 for j in jaws))
            closings = sum(1 for a, b in zip(jaws, jaws[1:]) if a >= 0.5 > b)
            self.assertGreaterEqual(closings, 12, f"{tool} should grip at least once per transfer")
            self.assertTrue(all(abs(v) < 0.15 for r in mine for v in r["pos"]), "board is about 10 cm")
            self.assertTrue(all(r["pos"][1] > 0 for r in mine), "tips stay above the board (+Y up)")
            self.assertTrue(all(sign * r["pos"][0] > 0 for r in mine), f"{tool} stays on its own side")
            path = sum(sum((a - b) ** 2 for a, b in zip(p["pos"], q["pos"])) ** 0.5 for p, q in zip(mine, mine[1:]))
            self.assertTrue(1.0 < path < 3.2, f"{tool} path {path:.2f} m: jitter must not dominate path length")

    def test_cli_on_sample(self):
        proc = subprocess.run([sys.executable, str(TOOLS / "validate_session.py"), str(SAMPLE), "--strict"],
                              capture_output=True, text=True, timeout=60)
        self.assertEqual(proc.returncode, 0, proc.stdout + proc.stderr)
        self.assertRegex(proc.stdout, r"OK: .*s_sample_peg\.jsonl: \d+ pose lines, 8 events, last t=59\.049, 0 warning")
        self.assertIn("task_end x1", proc.stdout)


# ---- sessions that must pass ------------------------------------------------------------------

class ValidSessionTests(TempFiles):
    def test_minimal_session(self):
        v = self.assertValid(good_session(), strict=True)
        self.assertEqual(v.warnings, [])

    def test_contract_examples_from_agents_md(self):
        lines = [
            '{"schema_version":1,"session_id":"s_0001","user_id":"u_01","task_id":"chole_cvs","case_id":"case_001","mode":"practice"}',
            '{"t":0,"event":"task_start"}',
            '{"t":12.34,"tool":"grasper_L","pos":[0.01,0.12,-0.03],"rot":[0,0,0,1],"jaw":0.8,"contact":"gallbladder","force":1.2}',
            '{"t":12.40,"event":"critical_contact:cystic_duct","tool":"hook"}',
            '{"t":31.2,"event":"overlay_answer","id":"q_014","choice":0}',
            '{"t":40.0,"event":"talk_start"}',
            '{"t":43.1,"event":"talk_end"}',
            '{"t":50.0,"event":"clip_placed:cystic_duct","tool":"clip_applier"}',
            '{"t":55.0,"event":"cut:cystic_duct","tool":"scissors"}',
            '{"t":60.0,"event":"task_end"}',
        ]
        self.assertEqual(vs.validate_lines(lines).errors, [])                          # built-in ID list
        self.assertEqual(vs.validate_lines(lines, manifest=self.manifest).errors, [])  # IDs from the manifest

    def test_crlf_line_ends_are_accepted(self):
        path = self.dir / "crlf.jsonl"
        path.write_bytes(("\r\n".join(dump(good_session())) + "\r\n").encode("utf-8"))
        self.assertEqual(vs.validate_file(str(path)).errors, [])

    def test_task_file_gives_steps_for_other_tasks(self):
        objs = chole_session()
        line = insert_before_end(objs, {"event": "step_complete:clip_duct"})
        self.assertFails(objs, "cannot check step 'clip_duct'", line=line)
        self.assertValid(objs, task_files=[self.task_chole])
        self.assertFails(objs, "cannot check step", task_files=[self.task_peg])  # a file for another task

    def test_extra_ids(self):
        objs = chole_session()
        objs[2]["contact"] = "common_bile_duct"
        self.assertFails(objs, "unknown contact structure ID 'common_bile_duct'", line=3)
        self.assertValid(objs, ids={"common_bile_duct"})
        ids_file = self.write_json("ids.json", {"ids": ["common_bile_duct"]})
        self.assertValid(objs, ids=ids_file)


# ---- corrupted sessions: each must fail with the right message ----------------------------------

def _mut(index=None, drop_key=None, insert_at=None, insert=None, delete=None, **set_keys):
    """Build a function that corrupts a good session in one way."""
    def apply(objs):
        if delete is not None:
            del objs[delete]
        if insert_at is not None:
            objs.insert(insert_at, insert)
        if index is not None:
            if drop_key is not None:
                del objs[index][drop_key]
            objs[index].update(set_keys)
        return objs
    return apply


# (name, corruption, expected error text, expected 1-based line or None)
# In good_session(): index 0 = header (line 1), 1 = task_start (line 2), 2 = first pose (line 3).
CORRUPTIONS = [
    # header
    ("schema_version 2", _mut(0, schema_version=2), "schema_version must be integer 1", 1),
    ("schema_version string", _mut(0, schema_version="1"), "schema_version must be integer 1", 1),
    ("schema_version true", _mut(0, schema_version=True), "schema_version must be integer 1", 1),
    ("header missing mode", _mut(0, drop_key="mode"), "header missing key 'mode'", 1),
    ("header missing case_id", _mut(0, drop_key="case_id"), "header missing key 'case_id'", 1),
    ("header unknown key", _mut(0, operator="x"), "header has unknown key 'operator'", 1),
    ("bad mode", _mut(0, mode="exam"), "mode must be one of", 1),
    ("unknown task", _mut(0, task_id="fls_knot_tying"), "unknown task_id 'fls_knot_tying'", 1),
    ("empty session_id", _mut(0, session_id=""), "header 'session_id' must be a non-empty string", 1),
    ("numeric user_id", _mut(0, user_id=7), "header 'user_id' must be a non-empty string", 1),
    ("null case_id", _mut(0, case_id=None), "header 'case_id' must be a string like 'case_001'", 1),
    ("free-text case_id", _mut(0, case_id="peg_board"), "header 'case_id' must be a string like 'case_001'", 1),
    ("box trainer on an anatomy case", _mut(0, case_id="case_001"), "is a box-trainer task: case_id must be 'case_000'", 1),
    ("no header", _mut(delete=0), "first line must be the session header", 1),
    ("second header", _mut(insert_at=5, insert=header()), "header line may only appear as line 1", 6),
    # lines
    ("truncated JSON", _mut(insert_at=4, insert='{"t":0.0,"tool":"grasper_L","pos":[0.01,'), "invalid JSON", 5),
    ("blank line", _mut(insert_at=4, insert=""), "blank line", 5),
    ("JSON array", _mut(insert_at=4, insert="[1,2,3]"), "line is not a JSON object", 5),
    ("NaN", _mut(insert_at=4, insert='{"t":NaN,"event":"drop"}'), "invalid JSON: non-finite number NaN", 5),
    ("duplicate key", _mut(insert_at=4, insert='{"t":0.0,"t":0.0,"event":"drop"}'), "duplicate key 't'", 5),
    ("invalid UTF-8", _mut(insert_at=4, insert=b'{"t":0.0,"event":"dr\xffop"}'), "not valid UTF-8", 5),
    ("neither pose nor event", _mut(insert_at=4, insert={"t": 0.0, "note": "hello"}), "neither a pose line", 5),
    ("event with pose fields", _mut(insert_at=4, insert={"t": 0.0, "event": "drop", "pos": [0, 0, 0]}),
     "line has both 'event' and pose fields", 5),
    # time
    ("t decreases", _mut(12, t=0.01), "'t' decreased: 0.01 after", 13),
    ("negative t", _mut(insert_at=2, insert=pose(-0.5)), "'t' is negative", 3),
    ("t is a string", _mut(4, t="0.0"), "'t' must be a finite number", 5),
    ("t is null", _mut(4, t=None), "'t' must be a finite number", 5),
    ("missing t", _mut(4, drop_key="t"), "missing 't'", 5),
    # pose
    ("unknown tool", _mut(2, tool="grasper_left"), "unknown tool 'grasper_left'", 3),
    ("tool wrong case", _mut(2, tool="Grasper_L"), "unknown tool 'Grasper_L'", 3),
    ("pose unknown key", _mut(2, velocity=[0, 0, 0]), "pose line has unknown key 'velocity'", 3),
    ("pose missing jaw", _mut(2, drop_key="jaw"), "pose line missing key 'jaw'", 3),
    ("pose missing contact", _mut(2, drop_key="contact"), "pose line missing key 'contact'", 3),
    ("pose missing force", _mut(2, drop_key="force"), "pose line missing key 'force'", 3),
    ("pose missing tool", _mut(2, drop_key="tool"), "pose line missing key 'tool'", 3),
    ("pos with 2 numbers", _mut(2, pos=[0, 0]), "pos must be 3 finite numbers", 3),
    ("pos with a string", _mut(2, pos=[0, "0", 0]), "pos must be 3 finite numbers", 3),
    ("rot with 3 numbers", _mut(2, rot=[0, 0, 1]), "rot must be quaternion [x,y,z,w]", 3),
    ("rot all zero", _mut(2, rot=[0, 0, 0, 0]), "rot is not unit length", 3),
    ("rot in degrees", _mut(2, rot=[0, 90, 0, 1]), "rot is not unit length", 3),
    ("jaw above 1", _mut(2, jaw=1.5), "jaw must be a number in [0,1]", 3),
    ("jaw negative", _mut(2, jaw=-0.1), "jaw must be a number in [0,1]", 3),
    ("jaw null", _mut(2, jaw=None), "jaw must be a number in [0,1]", 3),
    ("unknown contact", _mut(2, contact="peg_3"), "unknown contact structure ID 'peg_3'", 3),
    ("contact is a number", _mut(2, contact=3), "unknown contact structure ID 3", 3),
    ("force is a string", _mut(2, force="1.2"), "force must be null or a non-negative number", 3),
    ("force negative", _mut(2, force=-1.0), "force must be null or a non-negative number", 3),
    ("duplicate pose", _mut(insert_at=3, insert=pose(0.0)), "duplicate pose for grasper_L at t=0.0", 4),
    # events
    ("unknown event", _mut(insert_at=4, insert=event(0.0, "pause")), "unknown event 'pause'", 5),
    ("event wrong case", _mut(insert_at=4, insert=event(0.0, "Drop")), "unknown event 'Drop'", 5),
    ("free-text event", _mut(insert_at=4, insert=event(0.0, "note: hello")), "unknown event 'note: hello'", 5),
    ("event is a number", _mut(insert_at=4, insert=event(0.0, 5)), "event must be a non-empty string", 5),
    ("drop with argument", _mut(insert_at=4, insert=event(0.0, "drop:peg_3")), "event 'drop' takes no ':<arg>'", 5),
    ("unknown step", _mut(insert_at=4, insert=event(0.0, "step_complete:transfer_sideways")),
     "unknown step 'transfer_sideways' for task 'fls_peg_transfer'", 5),
    ("step without name", _mut(insert_at=4, insert=event(0.0, "step_complete:")), "needs ':<step>'", 5),
    ("step twice", _mut(insert_at=40, insert=event(1.0, "step_complete:transfer_out")), "step 'transfer_out' completed twice", None),
    ("critical_contact without id", _mut(insert_at=4, insert=event(0.0, "critical_contact")), "needs ':<structure_id>'", 5),
    ("cut with unknown id", _mut(insert_at=4, insert=event(0.0, "cut:spleen")), "unknown structure ID 'spleen'", 5),
    ("clip_placed with empty id", _mut(insert_at=4, insert=event(0.0, "clip_placed:")), "needs ':<structure_id>'", 5),
    ("event with unknown tool", _mut(insert_at=4, insert=event(0.0, "drop", tool="forceps")), "unknown tool 'forceps'", 5),
    ("event with unknown key", _mut(insert_at=4, insert=event(0.0, "drop", object="peg_3")), "event line has unknown key 'object'", 5),
    ("id on a non-answer event", _mut(insert_at=4, insert=event(0.0, "drop", id="q_1")), "event line has unknown key 'id'", 5),
    ("overlay_answer without id", _mut(insert_at=4, insert=event(0.0, "overlay_answer", choice=0)), "overlay_answer needs string 'id'", 5),
    ("overlay_answer without choice", _mut(insert_at=4, insert=event(0.0, "overlay_answer", id="q_1")),
     "overlay_answer needs integer 'choice' >= 0", 5),
    ("overlay_answer float choice", _mut(insert_at=4, insert=event(0.0, "overlay_answer", id="q_1", choice=0.0)),
     "overlay_answer needs integer 'choice' >= 0", 5),
    ("overlay_answer negative choice", _mut(insert_at=4, insert=event(0.0, "overlay_answer", id="q_1", choice=-1)),
     "overlay_answer needs integer 'choice' >= 0", 5),
    ("talk_end without talk_start", _mut(insert_at=4, insert=event(0.0, "talk_end")), "talk_end without talk_start", 5),
    ("talk_start never closed", _mut(insert_at=4, insert=event(0.0, "talk_start")), "talk_start never closed by talk_end", None),
    # ordering
    ("missing task_start", _mut(delete=1), "no task_start event in session", None),
    ("task_start late", _mut(1, t=0.5), "task_start must be at t=0, got t=0.5", 2),
    ("duplicate task_start", _mut(insert_at=2, insert=event(0.0, "task_start")), "duplicate task_start", 3),
    ("event before task_start", _mut(insert_at=1, insert=event(0.0, "drop")), "event 'drop' before task_start", 2),
    ("pose before task_start", _mut(insert_at=1, insert=pose(0.0, "hook")), "1 pose line(s) before task_start", 2),
    ("missing task_end", _mut(delete=-1), "no task_end event", None),
]


class CorruptedSessionTests(TempFiles):
    def test_each_corruption_fails_with_the_right_message(self):
        for name, corrupt, text, line in CORRUPTIONS:
            with self.subTest(name):
                self.assertFails(corrupt(good_session()), text, line=line)

    def test_corruption_table_starts_from_a_valid_session(self):
        self.assertValid(good_session(), strict=True)

    def test_lines_after_task_end(self):
        objs = good_session()
        end = objs[-1]["t"]
        self.assertFails(objs + [pose(end + 0.1)], "line after task_end", line=len(objs) + 1)
        self.assertFails(objs + [event(end, "drop")], "line after task_end", line=len(objs) + 1)
        self.assertFails(objs + [event(end, "task_end")], "line after task_end", line=len(objs) + 1)

    def test_anatomy_task_needs_a_real_case(self):
        self.assertFails(good_session(steps=False, task_id="chole_cvs"), "case_id 'case_000' is the box trainer", line=1)
        self.assertValid(chole_session())

    def test_manifest_checks_structure_ids_and_case(self):
        objs = chole_session()
        objs[2]["contact"] = "gallbladder"
        line = insert_before_end(objs, {"event": "critical_contact:cystic_duct", "tool": "hook"})
        self.assertValid(objs, manifest=self.manifest)
        # liver and cystic_artery are in the built-in list but not in this case's manifest
        objs[2]["contact"] = "liver"
        self.assertValid(objs)
        self.assertFails(objs, "unknown contact structure ID 'liver'", line=3, manifest=self.manifest)
        objs[2]["contact"] = None
        objs[line - 1]["event"] = "critical_contact:cystic_artery"
        self.assertFails(objs, "unknown structure ID 'cystic_artery'", line=line, manifest=self.manifest)
        # the manifest is for case_001
        other = good_session(steps=False, task_id="chole_cvs", case_id="case_002")
        self.assertFails(other, "does not match the manifest's case_id 'case_001'", line=1, manifest=self.manifest)
        # the box trainer has no manifest
        self.assertFails(good_session(), "does not match the manifest's case_id", line=1, manifest=self.manifest)

    def test_listed_ids_must_still_be_well_formed(self):
        # vertebrae_L1 is a real TotalSegmentator label, but AGENTS.md 2.3 and the schema want lowercase
        objs = chole_session()
        objs[2]["contact"] = "vertebrae_L1"
        line = insert_before_end(objs, {"event": "cut:vertebrae_L1"})
        v = self.assertFails(objs, "malformed contact structure ID 'vertebrae_L1'", line=3, ids={"vertebrae_L1"})
        self.assertIn(line, [ln for ln, msg in v.errors if "malformed structure ID 'vertebrae_L1'" in msg])
        task = self.write_json("odd_task.json", dict(TASK_CHOLE, steps=["Clip-Duct"]))
        objs = chole_session()
        line = insert_before_end(objs, {"event": "step_complete:Clip-Duct"})
        self.assertFails(objs, "malformed step name 'Clip-Duct'", line=line, task_files=[task])

    def test_bom_and_empty_file(self):
        lines = [line.encode("utf-8") for line in dump(good_session())]
        lines[0] = b"\xef\xbb\xbf" + lines[0]
        v = vs.validate_lines(lines)
        self.assertIn((1, "file starts with a UTF-8 BOM"), v.errors)
        v = vs.validate_lines([])
        self.assertEqual(v.errors, [(1, "file is empty (no header)")])

    def test_incomplete_session_flags(self):
        objs = good_session()[:-1]
        self.assertFails(objs, "no task_end event")
        v = self.assertValid(objs, allow_incomplete=True)
        self.assertTrue(any("no task_end event" in msg for _, msg in v.warnings))
        self.assertFails(objs, "no task_end event", allow_incomplete=True, strict=True)

    def test_pose_rate(self):
        for hz in (10.0, 20.0, 60.0, 90.0):
            objs = good_session(frames=60, hz=hz)
            v = self.assertValid(objs)
            self.assertEqual(len([m for _, m in v.warnings if "pose rate is" in m]), 2, (hz, v.warnings))
            self.assertFails(objs, "grasper_L pose rate is", strict_rate=True)
            self.assertFails(objs, "grasper_R pose rate is", strict=True)
        for hz in (30.0, 28.0, 33.0):  # within 20 %
            self.assertEqual(self.assertValid(good_session(frames=60, hz=hz)).warnings, [])

    def test_unity_time_rounding_is_within_rate_tolerance(self):
        # TelemetryLines.cs writes t with 3 decimals: 0, 0.033, 0.067, 0.1, ...
        objs = good_session(frames=90)
        for o in objs[1:]:
            o["t"] = round(o["t"], 3)
        self.assertEqual(self.assertValid(objs, strict=True).warnings, [])

    def test_warnings(self):
        objs = good_session()
        objs[2]["pos"] = [10.0, 120.0, -30.0]
        v = self.assertValid(objs)
        self.assertTrue(any("millimeters" in msg for _, msg in v.warnings), v.warnings)
        self.assertFails(objs, "millimeters", line=3, strict=True)

        objs = good_session(mode="assessed")
        line = insert_before_end(objs, {"event": "overlay_answer", "id": "q_1", "choice": 0})
        v = self.assertValid(objs)
        self.assertEqual([ln for ln, msg in v.warnings if "assessed" in msg], [line])

    def test_cli_exit_codes_and_line_numbers(self):
        def cli(*args):
            return subprocess.run([sys.executable, str(TOOLS / "validate_session.py"), *args],
                                  capture_output=True, text=True, timeout=60)

        objs = good_session()
        objs[2]["tool"] = "forceps"                                     # line 3
        objs.insert(6, event(objs[6]["t"], "explosion"))                # line 7
        objs[12]["t"] = 0.0                                             # line 13
        path = self.write_session("s_bad.jsonl", objs)
        proc = cli(path)
        self.assertEqual(proc.returncode, 1)
        self.assertRegex(proc.stdout, r"s_bad\.jsonl:3: error: unknown tool 'forceps'")
        self.assertRegex(proc.stdout, r"s_bad\.jsonl:7: error: unknown event 'explosion'")
        self.assertRegex(proc.stdout, r"s_bad\.jsonl:13: error: 't' decreased")
        self.assertIn("FAIL: 3 error(s)", proc.stdout)

        good = self.write_session("s_good.jsonl", chole_session())
        self.assertEqual(cli(good).returncode, 0)
        self.assertEqual(cli(good, "--manifest", self.manifest, "--task-file", self.task_chole, "--strict").returncode, 0)
        other = dict(MANIFEST, case_id="case_002")
        proc = cli(good, "--manifest", self.write_json("other_manifest.json", other))
        self.assertEqual(proc.returncode, 1)
        self.assertIn("does not match the manifest's case_id 'case_002'", proc.stdout)

        cut_short = self.write_session("s_short.jsonl", good_session()[:-1])
        self.assertEqual(cli(cut_short).returncode, 1)
        self.assertEqual(cli(cut_short, "--allow-incomplete").returncode, 0)
        self.assertEqual(cli(cut_short, "--allow-incomplete", "--strict").returncode, 1)

        self.assertEqual(cli(str(self.dir / "nope.jsonl")).returncode, 2)
        self.assertEqual(cli(good, "--manifest", str(self.dir / "nope.json")).returncode, 2)
        bad_task = self.write_json("bad_task.json", {"schema_version": 1, "task_id": "chole_cvs"})
        proc = cli(good, "--task-file", bad_task)
        self.assertEqual(proc.returncode, 2)
        self.assertIn("'steps' must be a list", proc.stderr)


# ---- agreement with /contracts/telemetry.schema.json (when present) ------------------------------

@unittest.skipUnless(SCHEMA.is_file(), f"{SCHEMA} not present")
class SchemaAgreementTests(unittest.TestCase):
    def setUp(self):
        self.schema = json.loads(SCHEMA.read_text(encoding="utf-8"))
        self.defs = self.schema["$defs"]

    def test_ids_and_keys(self):
        self.assertEqual(set(self.defs["tool_id"]["enum"]), vs.TOOL_IDS)
        self.assertEqual(set(self.defs["task_id"]["enum"]), vs.TASK_IDS)
        self.assertEqual(set(self.defs["header"]["required"]), vs.HEADER_KEYS)
        self.assertEqual(set(self.defs["header"]["properties"]["mode"]["enum"]), vs.MODES)
        self.assertEqual(set(self.defs["pose"]["required"]), vs.POSE_KEYS)
        self.assertEqual(set(self.defs["event"]["properties"]), {"t", "event", "tool", "id", "choice"})
        self.assertTrue(re.match(self.defs["header"]["properties"]["case_id"]["pattern"], vs.BOX_TRAINER_CASE_ID))

    def test_every_sample_line_matches_the_schema(self):
        try:
            import jsonschema
        except ImportError:
            self.skipTest("jsonschema not installed")
        validator = jsonschema.Draft202012Validator(self.schema)
        for number, line in enumerate(SAMPLE.read_text(encoding="utf-8").splitlines(), 1):
            errors = [e.message for e in validator.iter_errors(json.loads(line))]
            self.assertEqual(errors, [], f"line {number}: {line}")


# ---- replay server and client, end to end ---------------------------------------------------------

class ServerProcess:
    """replay_server.py in a subprocess on 127.0.0.1, port chosen by the OS (never 8765)."""

    def __init__(self, session, *args):
        self.proc = subprocess.Popen(
            [sys.executable, str(TOOLS / "replay_server.py"), str(session), "--host", "127.0.0.1", "--port", "0", *args],
            stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        self.log = []
        self._lines = queue.Queue()
        self._reader = threading.Thread(target=self._read, daemon=True)
        self._reader.start()
        self.port = self._wait_for_port()
        self.url = f"ws://127.0.0.1:{self.port}"

    def _read(self):
        for line in self.proc.stdout:
            self.log.append(line.rstrip("\n"))
            self._lines.put(line)
        self._lines.put(None)

    def _wait_for_port(self):
        deadline = time.monotonic() + 15
        while time.monotonic() < deadline:
            try:
                line = self._lines.get(timeout=0.2)
            except queue.Empty:
                continue
            if line is None:
                break
            match = re.search(r"\[serve\] ws://127\.0\.0\.1:(\d+) replaying", line)
            if match:
                return int(match.group(1))
        self.proc.kill()
        raise AssertionError("replay_server did not start:\n" + "\n".join(self.log))

    def alive(self):
        return self.proc.poll() is None

    def wait(self, timeout):
        code = self.proc.wait(timeout=timeout)
        self._reader.join(timeout=5)
        return code

    def stop(self):
        """Ctrl-C the server (SIGINT); return its exit code."""
        if self.alive():
            self.proc.send_signal(signal.SIGINT)
        try:
            code = self.proc.wait(timeout=10)
        except subprocess.TimeoutExpired:
            self.proc.kill()
            code = self.proc.wait()
        self._reader.join(timeout=5)
        self.proc.stdout.close()
        return code

    def log_text(self):
        return "\n".join(self.log)


def open_ws(url):
    # max_queue=None: keep reading while closing, or leaving a busy stream waits out the close timeout
    return connect(url, max_queue=None, close_timeout=3)


async def recv_n(ws, n, timeout=30.0):
    out = []
    deadline = time.monotonic() + timeout
    while len(out) < n:
        out.append(await asyncio.wait_for(ws.recv(), max(0.01, deadline - time.monotonic())))
    return out


async def assert_silent(test, ws, seconds):
    try:
        message = await asyncio.wait_for(ws.recv(), seconds)
    except asyncio.TimeoutError:
        return
    test.fail(f"expected no message for {seconds} s, got {message!r}")


@unittest.skipIf(os.name == "nt", "stops the server with SIGINT")
class ReplayServerTests(TempFiles):
    def start(self, session, *args):
        server = ServerProcess(session, *args)
        self.addCleanup(server.stop)
        self.assertNotEqual(server.port, 8765)
        self.assertNotEqual(server.port, 0)
        return server

    def test_end_to_end_stream_commands_and_auto_answer(self):
        server = self.start(SAMPLE, "--speed", "1000", "--auto-answer")
        file_lines = SAMPLE.read_text(encoding="utf-8").splitlines()
        end_t = json.loads(file_lines[-1])["t"]

        async def scenario():
            async with open_ws(server.url) as ws:
                # 1. the whole session, header first, byte for byte
                received = await recv_n(ws, len(file_lines))
                self.assertEqual(received[0], file_lines[0])
                self.assertEqual(received, file_lines)
                self.assertEqual(vs.validate_lines(received, strict=True).errors, [])

                # 2. things the socket must survive (AGENTS.md 4.18), on this same connection
                await ws.send(json.dumps({"cmd": "definitely_not_a_command", "id": "x"}))
                await ws.send("this is not json {")
                await ws.send("[1, 2, 3]")
                await ws.send(json.dumps({"no_cmd": True}))
                await ws.send(b"\x00\x01\x02")
                await ws.send(json.dumps({"cmd": "overlay_show", "id": "x_1", "kind": "hologram", "text": "?"}))
                await ws.send(json.dumps({"cmd": "overlay_show", "id": "x_2", "kind": ["quiz"], "options": ["a"]}))
                await ws.send(json.dumps({"cmd": "overlay_show", "kind": "quiz", "options": ["a"]}))
                await ws.send("[" * 100000)
                await ws.send(json.dumps({"cmd": "overlay_clear", "id": "q_never_shown"}))

                # 3. a caption gets no answer; a quiz gets one about half a second later
                await ws.send(json.dumps(CAPTION))
                await ws.send(json.dumps(QUIZ))
                sent_at = time.monotonic()
                answer = json.loads(await asyncio.wait_for(ws.recv(), 5))
                elapsed = time.monotonic() - sent_at
                self.assertEqual(answer, {"t": end_t, "event": "overlay_answer", "id": "q_014", "choice": 0})
                self.assertTrue(0.3 <= elapsed <= 3.0, elapsed)
                await assert_silent(self, ws, 0.8)

                # 4. a quiz cleared before the answer is due gets none
                await ws.send(json.dumps(dict(QUIZ, id="q_015")))
                await ws.send(json.dumps({"cmd": "overlay_clear", "id": "q_015"}))
                await assert_silent(self, ws, 1.2)

                # 5. a second client: the server is still up and broadcasts the answer to both
                async with open_ws(server.url) as ws2:
                    await ws2.send(json.dumps(dict(QUIZ, id="q_016")))
                    for sock in (ws, ws2):
                        self.assertEqual(json.loads(await asyncio.wait_for(sock.recv(), 5))["id"], "q_016")

        asyncio.run(scenario())
        self.assertTrue(server.alive(), server.log_text())
        self.assertEqual(server.stop(), 0, server.log_text())  # clean shutdown on Ctrl-C
        log = server.log_text()
        self.assertNotIn("Traceback", log)
        self.assertIn("ignored unknown cmd 'definitely_not_a_command'", log)
        self.assertIn("ignored non-JSON message", log)
        self.assertIn("ignored message without string 'cmd'", log)
        self.assertIn("ignored binary frame (3 bytes)", log)
        self.assertIn("ignored overlay_show with unknown kind 'hologram'", log)
        self.assertIn("ignored overlay_show with unknown kind ['quiz']", log)
        self.assertIn("ignored overlay_show without string 'id'", log)
        self.assertIn("overlay_show id=q_014 kind=quiz", log)
        self.assertIn("overlay_show id=c_015 kind=caption", log)
        self.assertIn("q_015 cleared before it was answered", log)
        self.assertIn('[auto] {"t":%s,"event":"overlay_answer","id":"q_014","choice":0}' % end_t, log)
        self.assertIn("[serve] stopped", log)

    def test_no_auto_answer_unless_asked(self):
        path = self.write_session("s_0001.jsonl", good_session())
        server = self.start(path, "--speed", "1000")

        async def scenario():
            async with open_ws(server.url) as ws:
                await recv_n(ws, len(good_session()))
                await ws.send(json.dumps(QUIZ))
                await assert_silent(self, ws, 1.2)

        asyncio.run(scenario())
        self.assertEqual(server.stop(), 0, server.log_text())

    def test_pacing_late_joiner_and_loop(self):
        lines = dump(good_session(frames=61))  # two seconds of session time
        path = self.write_session("s_paced.jsonl", good_session(frames=61))
        server = self.start(path, "--speed", "2", "--loop", "--auto-answer")

        async def scenario():
            async with open_ws(server.url) as first:
                started = time.monotonic()
                await ws_send_later(first, json.dumps(QUIZ), 0.0)
                await asyncio.sleep(0.3)
                async with open_ws(server.url) as late:
                    # a client that joins mid-playback gets the header, then the stream from that point
                    late_lines = await recv_n(late, 3, timeout=5)
                    self.assertEqual(late_lines[0], lines[0])
                    self.assertGreater(json.loads(late_lines[1])["t"], 0.3)
                received = await recv_n(first, len(lines) + 1, timeout=10)  # every line + the answer
                elapsed = time.monotonic() - started
                answers = [x for x in received if "overlay_answer" in x]
                self.assertEqual(len(answers), 1)
                self.assertEqual([x for x in received if "overlay_answer" not in x], lines)
                # two seconds of session at x2 take about one second
                self.assertTrue(0.8 <= elapsed <= 4.0, elapsed)
                # the injected answer carries the playback time and keeps the stream in time order
                self.assertTrue(0.5 <= json.loads(answers[0])["t"] <= 2.0, answers[0])
                self.assertEqual(vs.validate_lines(received).errors, [])
                # --loop: after a one second gap the session starts again with the header
                self.assertEqual(await recv_n(first, 2, timeout=5), lines[:2])

        async def ws_send_later(ws, text, delay):
            await asyncio.sleep(delay)
            await ws.send(text)

        asyncio.run(scenario())
        self.assertEqual(server.stop(), 0, server.log_text())

    def test_no_late_header_behaves_like_unity(self):
        lines = dump(good_session(frames=61))
        path = self.write_session("s_late.jsonl", good_session(frames=61))
        server = self.start(path, "--no-late-header")

        async def scenario():
            async with open_ws(server.url) as first:
                self.assertEqual(await asyncio.wait_for(first.recv(), 5), lines[0])  # first client: header
                await asyncio.sleep(0.3)
                async with open_ws(server.url) as late:
                    got = json.loads(await asyncio.wait_for(late.recv(), 5))
                    self.assertNotIn("schema_version", got)                           # late client: no header
                    self.assertGreater(got["t"], 0.2)

        asyncio.run(scenario())
        self.assertEqual(server.stop(), 0, server.log_text())

    def test_auto_answer_time_is_not_rounded_below_the_last_line(self):
        async def scenario():
            rp = replay_server.Replay("{}", [(12.3333, "{}")], 1.0, False, True, False)
            sent = []
            rp.send_all = sent.append
            rp.t_now = 12.3333
            original_log, replay_server.log = replay_server.log, lambda msg: None
            try:
                rp.answer("q_1")
            finally:
                replay_server.log = original_log
            return json.loads(sent[0])

        self.assertEqual(asyncio.run(scenario()), {"t": 12.3333, "event": "overlay_answer", "id": "q_1", "choice": 0})

    def test_exit_on_end(self):
        path = self.write_session("s_exit.jsonl", good_session())
        server = self.start(path, "--speed", "1000", "--no-wait", "--exit-on-end")
        self.assertEqual(server.wait(timeout=10), 0, server.log_text())
        self.assertIn("[serve] stopped", server.log_text())

    def test_sigterm_also_stops_cleanly(self):
        path = self.write_session("s_term.jsonl", good_session())
        server = self.start(path)
        server.proc.send_signal(signal.SIGTERM)
        self.assertEqual(server.wait(timeout=10), 0, server.log_text())
        self.assertIn("[serve] stopped", server.log_text())

    def test_bad_session_file_exits_2(self):
        path = self.dir / "broken.jsonl"
        path.write_text(json.dumps(header()) + "\n" + '{"event":"task_start"}\n' + "[1]\n", encoding="utf-8")
        for bad, text in ((path, "line 2: missing numeric 't'"), (self.dir / "nope.jsonl", "No such file")):
            proc = subprocess.run([sys.executable, str(TOOLS / "replay_server.py"), str(bad), "--port", "0"],
                                  capture_output=True, text=True, timeout=30)
            self.assertEqual(proc.returncode, 2, proc.stdout + proc.stderr)
            self.assertIn(text, proc.stderr)
            self.assertNotIn("Traceback", proc.stderr)


@unittest.skipIf(os.name == "nt", "stops the server with SIGINT")
class WsClientTests(TempFiles):
    def run_client(self, *args, stdin_text=None):
        return subprocess.run([sys.executable, str(TOOLS / "ws_client.py"), *args],
                              input=stdin_text, stdin=None if stdin_text is not None else subprocess.DEVNULL,
                              capture_output=True, text=True, timeout=30)

    def test_client_prints_lines_sends_commands_and_captures(self):
        server = ServerProcess(SAMPLE, "--speed", "1000", "--auto-answer")
        self.addCleanup(server.stop)
        file_lines = SAMPLE.read_text(encoding="utf-8").splitlines()
        capture = self.dir / "capture.jsonl"
        proc = self.run_client("--url", server.url, "--events-only", "--send-quiz", "--send-unknown",
                               "--send", '{"cmd":"overlay_clear","id":"c_1"}', "--send-raw", "not json",
                               "--duration", "2", "--out", str(capture))
        self.assertEqual(proc.returncode, 0, proc.stderr)
        printed = [line for line in proc.stdout.splitlines() if not line.startswith("#")]
        events = [line for line in file_lines if '"pos"' not in line]
        self.assertEqual(printed[:len(events)], events)                 # header + events, poses hidden
        self.assertEqual(json.loads(printed[-1]), {"t": json.loads(file_lines[-1])["t"], "event": "overlay_answer",
                                                   "id": "q_014", "choice": 0})
        self.assertEqual(len(printed), len(events) + 1)
        captured = capture.read_text(encoding="utf-8").splitlines()
        self.assertEqual(captured[:-1], file_lines)                     # the capture keeps every line, poses too
        self.assertEqual(captured[-1], printed[-1])
        self.assertIn('# sent {"cmd":"overlay_clear","id":"c_1"}', proc.stdout)
        self.assertIn("# sent not json", proc.stdout)
        self.assertIn("'pose': %d" % (len(file_lines) - len(events)), proc.stdout)
        self.assertEqual(server.stop(), 0, server.log_text())
        self.assertIn("ignored unknown cmd 'self_destruct'", server.log_text())
        self.assertIn("overlay_clear id=c_1", server.log_text())

    def test_client_sends_lines_typed_on_stdin(self):
        path = self.write_session("s_typed.jsonl", good_session())
        server = ServerProcess(path, "--speed", "1000", "--auto-answer")
        self.addCleanup(server.stop)
        proc = self.run_client("--url", server.url, "-i", "--duration", "2",
                               stdin_text=json.dumps(QUIZ) + "\n\nnot json\n")
        self.assertEqual(proc.returncode, 0, proc.stderr)
        printed = [line for line in proc.stdout.splitlines() if not line.startswith("#")]
        self.assertEqual(printed[:-1], dump(good_session()))            # poses are printed by default
        self.assertEqual(json.loads(printed[-1])["id"], "q_014")
        self.assertIn("# warning: not valid JSON, sending it anyway", proc.stdout)
        self.assertEqual(server.stop(), 0, server.log_text())
        self.assertIn("ignored non-JSON message", server.log_text())

    def test_client_max_lines(self):
        server = ServerProcess(SAMPLE, "--speed", "1000")
        self.addCleanup(server.stop)
        proc = self.run_client("--url", server.url, "--max-lines", "5")
        self.assertEqual(proc.returncode, 0, proc.stderr)
        printed = [line for line in proc.stdout.splitlines() if not line.startswith("#")]
        self.assertEqual(printed, SAMPLE.read_text(encoding="utf-8").splitlines()[:5])

    def test_client_reports_connection_failure(self):
        proc = self.run_client("--url", "ws://127.0.0.1:1", "--duration", "2")
        self.assertEqual(proc.returncode, 2)
        self.assertIn("cannot connect", proc.stderr)
        proc = self.run_client("--url", "not a url", "--duration", "2")
        self.assertEqual(proc.returncode, 2)
        self.assertNotIn("Traceback", proc.stderr)


if __name__ == "__main__":
    unittest.main()
