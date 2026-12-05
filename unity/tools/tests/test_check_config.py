"""Tests for unity/tools/check_config.py. Standard library only. Run from the repo root:

    python3 -m unittest unity/tools/tests/test_check_config.py -v

Temp folders go under $SURGSIM_TEST_TMP when set, else the system temp folder.
"""
import io
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[1]
UNITY = TOOLS.parent
sys.path.insert(0, str(TOOLS))

import check_config as cc  # noqa: E402

SCRIPT = TOOLS / "check_config.py"
FIXTURES = UNITY / "cs-tests" / "fixtures" / "config" / "tasks"
PROFILES = UNITY / "config" / "profiles"

# Same content as C's task files on origin/c/fake-session-scorer and origin/c/phase2, used when the
# fixture copies in unity/cs-tests/fixtures/config/tasks are absent.
PEG_JSON = """{
  "schema_version": 1,
  "task_id": "fls_peg_transfer",
  "steps": ["transfer_out", "transfer_back"],
  "metrics": {
    "time_s": {
      "target": 48,
      "max": 300,
      "source": "Target 48 s: FLS Technical Skills Proficiency-Based Training Curriculum (Scott and Ritter, SAGES FLS committee, updated May 2019), Task 1 proficiency level. Max 300 s: FLS Manual Skills Written Instructions and Performance Guidelines (revised February 2014), Task 1 maximum time."
    },
    "drops": {
      "max": 0,
      "source": "FLS Technical Skills Proficiency-Based Training Curriculum (Scott and Ritter, SAGES FLS committee, updated May 2019), Task 1 allowable errors: no objects dropped outside the field of view."
    },
    "path_m": {},
    "critical_contacts": {}
  }
}
"""
CHOLE_JSON = """{
  "schema_version": 1,
  "task_id": "chole_cvs",
  "steps": [
    "retract_gallbladder",
    "clear_triangle",
    "expose_cystic_plate",
    "critical_view",
    "clip_duct",
    "clip_artery",
    "divide_duct",
    "divide_artery"
  ],
  "metrics": {
    "time_s": {},
    "critical_contacts": {},
    "path_m": {}
  }
}
"""


def real_task_text(task_id):
    f = FIXTURES / f"{task_id}.json"
    if f.is_file():
        return f.read_text(encoding="utf-8")
    return PEG_JSON if task_id == "fls_peg_transfer" else CHOLE_JSON


def peg(**over):
    d = json.loads(real_task_text("fls_peg_transfer"))
    d.update(over)
    return d


class TmpCase(unittest.TestCase):
    def setUp(self):
        base = os.environ.get("SURGSIM_TEST_TMP") or os.path.join(tempfile.gettempdir(), "surgsim-config-tests")
        os.makedirs(base, exist_ok=True)
        self.tmp = Path(tempfile.mkdtemp(prefix="check_config_", dir=base))
        self.addCleanup(shutil.rmtree, self.tmp, ignore_errors=True)

    def write(self, rel, content):
        p = self.tmp / rel
        p.parent.mkdir(parents=True, exist_ok=True)
        if not isinstance(content, str):
            content = json.dumps(content)
        p.write_text(content, encoding="utf-8")
        return p

    def task(self, content, name="fls_peg_transfer"):
        return cc.check_task(str(self.write(f"t/{name}.json", content)))

    def assertErr(self, result, fragment):
        errors, _ = result
        self.assertTrue(any(fragment in e for e in errors), f"no error containing {fragment!r} in {errors}")

    def assertOk(self, result):
        errors, _ = result
        self.assertEqual(errors, [])


class TaskFiles(TmpCase):
    def test_real_peg(self):
        errors, warnings = self.task(real_task_text("fls_peg_transfer"))
        self.assertEqual((errors, warnings), ([], []))

    def test_real_chole(self):
        errors, warnings = self.task(real_task_text("chole_cvs"), "chole_cvs")
        self.assertEqual((errors, warnings), ([], []))

    def test_fixture_copies_match_embedded(self):
        for tid, text in (("fls_peg_transfer", PEG_JSON), ("chole_cvs", CHOLE_JSON)):
            f = FIXTURES / f"{tid}.json"
            if f.is_file():
                self.assertEqual(json.loads(f.read_text(encoding="utf-8")), json.loads(text), tid)

    def test_malformed(self):
        self.assertErr(self.task('{"schema_version": 1,'), "malformed JSON at line 1")

    def test_trailing_comma_and_comment(self):
        self.assertErr(self.task('{"schema_version": 1,}'), "malformed JSON")
        self.assertErr(self.task('// c\n{}'), "malformed JSON")

    def test_trailing_content(self):
        self.assertErr(self.task(real_task_text("fls_peg_transfer") + " x"), "malformed JSON")

    def test_duplicate_key(self):
        self.assertErr(self.task('{"schema_version":1,"schema_version":1}'), "duplicate key 'schema_version'")

    def test_duplicate_key_nested(self):
        text = real_task_text("fls_peg_transfer").replace('"path_m": {}', '"path_m": {"max":1,"max":2}')
        self.assertErr(self.task(text), "duplicate key 'max'")

    def test_nan_infinity_overflow(self):
        for bad in ("NaN", "Infinity", "-Infinity", "1e400", "1" + "0" * 400):
            d = json.dumps(peg()).replace('"target": 48', f'"target": {bad}')
            self.assertErr(self.task(d), "malformed JSON")

    def test_root_not_object(self):
        self.assertErr(self.task("[]"), "root must be a JSON object")

    def test_schema_version(self):
        self.assertErr(self.task(peg(schema_version=2)), "schema_version is 2; this build reads 1. Tell C.")
        self.assertErr(self.task(peg(schema_version="1")), 'schema_version is the string "1"')
        self.assertErr(self.task(peg(schema_version=True)), "schema_version is true")
        self.assertErr(self.task(peg(schema_version=None)), "schema_version is null")
        d = peg()
        del d["schema_version"]
        self.assertErr(self.task(d), "schema_version is missing")
        text = json.dumps(peg()).replace('"schema_version": 1', '"schema_version": 1.0')
        self.assertErr(self.task(text), "schema_version is 1.0")

    def test_task_id(self):
        self.assertErr(self.task(peg(task_id="chole_cvs")), "does not match the file name 'fls_peg_transfer'")
        self.assertErr(self.task(peg(task_id="fls_suturing"), "fls_suturing"), "not in AGENTS.md 2.3 task list")
        self.assertErr(self.task(peg(task_id="FLS_peg_transfer"), "FLS_peg_transfer"), "must be lowercase")
        self.assertErr(self.task(peg(task_id=7)), "task_id is 7; expected a string")
        d = peg()
        del d["task_id"]
        self.assertErr(self.task(d), "task_id is missing")

    def test_steps(self):
        self.assertErr(self.task(peg(steps=[])), "steps is empty")
        self.assertErr(self.task(peg(steps="transfer_out")), "steps is the string")
        self.assertErr(self.task(peg(steps=["a", "a"])), "steps[1] 'a' is a duplicate")
        self.assertErr(self.task(peg(steps=["a", "Transfer_out"])), "steps[1] 'Transfer_out' must be lowercase")
        self.assertErr(self.task(peg(steps=["step:one"])), "steps[0] 'step:one'")
        self.assertErr(self.task(peg(steps=["step one"])), "steps[0] 'step one'")
        self.assertErr(self.task(peg(steps=[""])), "steps[0] ''")
        self.assertErr(self.task(peg(steps=["a", 3])), "steps[1] is 3; expected a string")
        self.assertErr(self.task(peg(steps=["a\n"])), "steps[0]")
        d = peg()
        del d["steps"]
        self.assertErr(self.task(d), "steps is missing")

    def test_metrics_shape(self):
        self.assertErr(self.task(peg(metrics=[])), "metrics is an array; expected an object")
        d = peg()
        del d["metrics"]
        self.assertErr(self.task(d), "metrics is missing")
        self.assertErr(self.task(peg(metrics={"time_s": 5})), "metric 'time_s' is 5; expected an object")
        self.assertErr(self.task(peg(metrics={"Time": {}})), "metric name 'Time'")
        self.assertOk(self.task(peg(metrics={})))

    def test_metric_values(self):
        self.assertErr(self.task(peg(metrics={"time_s": {"target": "48", "source": "s"}})),
                       "metric 'time_s' target is the string \"48\"; expected a number")
        self.assertErr(self.task(peg(metrics={"time_s": {"target": True, "source": "s"}})),
                       "metric 'time_s' target is true; expected a number")
        self.assertErr(self.task(peg(metrics={"drops": {"max": -1, "source": "s"}})),
                       "metric 'drops' max is -1; must be 0 or more")
        self.assertErr(self.task(peg(metrics={"drops": {"max": None, "source": "s"}})),
                       "metric 'drops' max is null; expected a number")
        self.assertErr(self.task(peg(metrics={"drops": {"max": 0, "source": 5}})),
                       "metric 'drops' source is 5; expected a string")
        self.assertOk(self.task(peg(metrics={"drops": {"max": 0.5, "target": 0, "source": "s"}})))

    def test_no_source_is_warning(self):
        for src in ({}, {"source": None}, {"source": ""}, {"source": "  "}):
            m = {"target": 1, "max": 2}
            m.update(src)
            errors, warnings = self.task(peg(metrics={"time_s": m}))
            self.assertEqual(errors, [])
            self.assertEqual(warnings, [
                "metric 'time_s' target has no source; shown as raw metric without a pass line (AGENTS.md 2.6)",
                "metric 'time_s' max has no source; shown as raw metric without a pass line (AGENTS.md 2.6)"])

    def test_contract3_example(self):
        # AGENTS.md Contract 3 example: critical_contacts {"max":0} has no source.
        d = {"schema_version": 1, "task_id": "fls_peg_transfer", "steps": ["transfer_out", "transfer_back"],
             "metrics": {"time_s": {"target": 48, "max": 300, "source": "FLS manual skills guidelines; UW curriculum goal"},
                         "drops": {"max": 0, "source": "same"}, "path_m": {}, "critical_contacts": {"max": 0}}}
        errors, warnings = self.task(d)
        self.assertEqual(errors, [])
        self.assertEqual(len(warnings), 1)
        self.assertIn("'critical_contacts' max has no source", warnings[0])

    def test_unknown_keys_warn(self):
        errors, warnings = self.task(peg(version_note="x", metrics={"time_s": {"unit": "s"}}))
        self.assertEqual(errors, [])
        self.assertIn("metric 'time_s' has unknown key 'unit'; ignored", warnings)
        self.assertIn("unknown top-level key 'version_note'; ignored", warnings)

    def test_bom_accepted(self):
        p = self.tmp / "t" / "chole_cvs.json"
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_bytes(b"\xef\xbb\xbf" + real_task_text("chole_cvs").encode("utf-8"))
        self.assertOk(cc.check_task(str(p)))

    def test_missing_file(self):
        self.assertErr(cc.check_task(str(self.tmp / "nope" / "chole_cvs.json")), "file not found. Tell C.")


class Profiles(TmpCase):
    def setUp(self):
        super().setUp()
        self.tasks = self.tmp / "tasks"
        self.write("tasks/fls_peg_transfer.json", real_task_text("fls_peg_transfer"))
        self.write("tasks/chole_cvs.json", real_task_text("chole_cvs"))
        self.assets = self.tmp / "assets"
        self.write("assets/case_001/manifest.json", {"schema_version": 1, "case_id": "case_001", "structures": []})

    def prof(self, content, name=None, tasks=True, assets=True):
        if isinstance(content, dict):
            name = name or content.get("profile_id") or "p"
        p = self.write(f"profiles/{name}.json", content)
        return cc.check_profile(str(p), str(self.tasks) if tasks else None, str(self.assets) if assets else None)

    PEG = {"schema_version": 1, "profile_id": "example_peg", "site": "Example site (fictional)",
           "task_id": "fls_peg_transfer", "case_id": "case_000", "mode": "practice"}
    ANAT = {"schema_version": 1, "profile_id": "example_anatomy", "site": "Example site (fictional)",
            "case_id": "case_001", "mode": "practice"}
    CHOLE = {"schema_version": 1, "profile_id": "example_chole", "site": "Example site (fictional)",
             "task_id": "chole_cvs", "case_id": "case_001", "room_id": "or_default", "mode": "practice"}

    def with_(self, base, **over):
        d = dict(base)
        for k, v in over.items():
            if v is ...:
                d.pop(k, None)
            else:
                d[k] = v
        return d

    def test_valid(self):
        for d in (self.PEG, self.ANAT, self.CHOLE):
            self.assertEqual(self.prof(d), ([], []), d["profile_id"])

    def test_room_or_mode_only(self):
        self.assertOk(self.prof({"schema_version": 1, "profile_id": "r", "room_id": "or_default"}))
        self.assertOk(self.prof({"schema_version": 1, "profile_id": "m", "mode": "assessed"}))

    def test_task_warnings_copied(self):
        self.write("tasks/fls_peg_transfer.json", peg(metrics={"x": {"max": 1}}))
        errors, warnings = self.prof(self.PEG)
        self.assertEqual(errors, [])
        self.assertEqual(len(warnings), 1)
        self.assertIn("metric 'x' max has no source", warnings[0])

    def test_unknown_key_tools(self):
        self.assertErr(self.prof(self.with_(self.PEG, tools=["grasper_L"])), "unknown key 'tools'")

    def test_profile_id(self):
        self.assertErr(self.prof(self.PEG, name="other"), "profile_id 'example_peg' must equal the file name 'other'")
        self.assertErr(self.prof(self.with_(self.PEG, profile_id="Bad"), name="Bad"), "must be lowercase")
        self.assertErr(self.prof(self.with_(self.PEG, profile_id=...), name="x"), "profile_id is missing")
        self.assertErr(self.prof(self.with_(self.PEG, profile_id=3), name="x"), "profile_id must be a string")

    def test_schema_version(self):
        self.assertErr(self.prof(self.with_(self.PEG, schema_version=2)), "schema_version is 2; this build reads 1")
        self.assertErr(self.prof(self.with_(self.PEG, schema_version="1")), 'schema_version is the string "1"')
        self.assertErr(self.prof(self.with_(self.PEG, schema_version=...)), "schema_version is missing")
        self.assertErr(self.prof(self.with_(self.PEG, schema_version=True)), "schema_version is true")

    def test_names_nothing(self):
        self.assertErr(self.prof({"schema_version": 1, "profile_id": "n", "site": "x"}), "names nothing")

    def test_bad_values(self):
        self.assertErr(self.prof(self.with_(self.PEG, mode="exam")), "mode 'exam' must be 'practice' or 'assessed'")
        self.assertErr(self.prof(self.with_(self.ANAT, case_id="case_1")), "case_id 'case_1' must look like case_000")
        self.assertErr(self.prof(self.with_(self.ANAT, case_id="case_0001")), "must look like case_000")
        self.assertErr(self.prof(self.with_(self.PEG, task_id="fls_suturing")), "not in the AGENTS.md 2.3 task list")
        self.assertErr(self.prof(self.with_(self.CHOLE, room_id="OR-1")), "room_id 'OR-1'")
        self.assertErr(self.prof(self.with_(self.PEG, site="")), "site is empty; remove the key instead")
        self.assertErr(self.prof(self.with_(self.PEG, mode=1)), "mode must be a string, got 1")

    def test_null_is_unset(self):
        self.assertOk(self.prof(self.with_(self.ANAT, site=None, room_id=None)))

    def test_pairing(self):
        self.assertErr(self.prof(self.with_(self.CHOLE, case_id="case_000")), "needs a scan case, not 'case_000'")
        self.assertErr(self.prof(self.with_(self.PEG, case_id="case_001")),
                       "box-trainer task and needs case_id 'case_000', got 'case_001'")

    def test_missing_task_file(self):
        os.remove(self.tasks / "chole_cvs.json")
        self.assertErr(self.prof(self.CHOLE), "file not found. Tell C.")
        self.assertErr(self.prof(self.CHOLE, tasks=False), "needs the tasks folder")

    def test_bad_task_file(self):
        self.write("tasks/chole_cvs.json", peg(task_id="chole_cvs", steps=["A"]))
        self.assertErr(self.prof(self.CHOLE), "steps[0] 'A' must be lowercase")

    def test_missing_manifest(self):
        self.assertErr(self.prof(self.with_(self.ANAT, case_id="case_009")), "has no manifest at")
        self.assertErr(self.prof(self.ANAT, assets=False), "needs the assets folder, which was not found. Ask A.")

    def test_case_000_needs_no_manifest(self):
        self.assertOk(self.prof(self.PEG, assets=False))

    def test_malformed(self):
        self.assertErr(self.prof('{"schema_version":1,', name="m"), "not valid JSON")
        self.assertErr(self.prof('{"schema_version":1,"profile_id":"d","profile_id":"d","mode":"practice"}', name="d"),
                       "duplicate key 'profile_id'")
        self.assertErr(self.prof("[1]", name="a"), "root must be a JSON object")


class Cli(TmpCase):
    def run_cli(self, *args):
        out, err = io.StringIO(), io.StringIO()
        with redirect_stdout(out), redirect_stderr(err):
            rc = cc.main(list(args))
        return rc, out.getvalue(), err.getvalue()

    def test_task_ok(self):
        p = self.write("t/chole_cvs.json", real_task_text("chole_cvs"))
        rc, out, _ = self.run_cli("task", str(p))
        self.assertEqual(rc, 0)
        self.assertIn(f"OK: {p}", out)

    def test_task_error_and_warning_lines(self):
        p = self.write("t/fls_peg_transfer.json", peg(extra=1, steps=["A"]))
        rc, out, _ = self.run_cli("task", str(p))
        self.assertEqual(rc, 1)
        self.assertIn(f"{p}: error: steps[0] 'A' must be lowercase letters, digits and '_'. Tell C.", out)
        self.assertIn(f"{p}: warning: unknown top-level key 'extra'; ignored", out)

    def test_unreadable_is_2(self):
        good = self.write("t/chole_cvs.json", real_task_text("chole_cvs"))
        rc, _, err = self.run_cli("task", str(good), str(self.tmp / "missing.json"))
        self.assertEqual(rc, 2)
        self.assertIn("missing.json: error: file not found", err)

    def test_profile_dirs(self):
        self.write("tasks/fls_peg_transfer.json", real_task_text("fls_peg_transfer"))
        p = self.write("profiles/example_peg.json", Profiles.PEG)
        rc, out, _ = self.run_cli("profile", str(p), "--tasks-dir", str(self.tmp / "tasks"),
                                  "--assets-dir", str(self.tmp / "assets"))
        self.assertEqual(rc, 0, out)
        rc, out, _ = self.run_cli("profile", str(p), "--tasks-dir", str(self.tmp / "none"))
        self.assertEqual(rc, 1)
        self.assertIn("error: task file", out)

    def test_subprocess(self):
        p = self.write("t/fls_peg_transfer.json", real_task_text("fls_peg_transfer"))
        r = subprocess.run([sys.executable, str(SCRIPT), "task", str(p)], capture_output=True, text=True)
        self.assertEqual(r.returncode, 0, r.stdout + r.stderr)
        r = subprocess.run([sys.executable, str(SCRIPT)], capture_output=True, text=True)
        self.assertEqual(r.returncode, 2)  # argparse usage error


class ShippedProfiles(TmpCase):
    """unity/config/profiles/*.json pass with the two real task files and the repo's assets folder."""

    def test_example_profiles(self):
        files = sorted(PROFILES.glob("*.json"))
        if not files:
            self.skipTest("no profiles yet")
        self.write("tasks/fls_peg_transfer.json", real_task_text("fls_peg_transfer"))
        self.write("tasks/chole_cvs.json", real_task_text("chole_cvs"))
        root = cc.find_repo_root(str(TOOLS))
        assets = os.path.join(root, "assets") if root else None
        if not assets or not os.path.isdir(os.path.join(assets, "case_001")):
            # Assets are A's folder; stand in a manifest so only B's format is under test.
            self.write("assets/case_001/manifest.json", {"schema_version": 1, "case_id": "case_001"})
            assets = str(self.tmp / "assets")
        for f in files:
            with self.subTest(profile=f.name):
                self.assertEqual(cc.check_profile(str(f), str(self.tmp / "tasks"), assets), ([], []))


if __name__ == "__main__":
    unittest.main()
