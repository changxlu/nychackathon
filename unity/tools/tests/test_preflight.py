"""Tests for unity/tools/preflight.py. Run from the repo root:

    python3 -m unittest discover -s unity/tools/tests -v

Standard library only. Every test builds a fake repo in a temporary folder and injects a fake
command runner, except the last one, which runs the real script read-only on this repo.
"""
import contextlib
import io
import json
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

TOOLS = Path(__file__).resolve().parents[1]
REPO_ROOT = TOOLS.parents[1]
sys.path.insert(0, str(TOOLS))

import preflight  # noqa: E402

VERSION = "6000.3.30f1"
CHANGESET = "2fdaaa454674"
IDS = {"schema_version": 1,
       "structures": ["liver", "gallbladder", "cystic_duct", "cystic_artery", "common_bile_duct"]}
KNOWN_IDS = set(IDS["structures"])
LFS_POINTER = ("version https://git-lfs.github.com/spec/v1\n"
               "oid sha256:4d7a214614ab2935c943f9e0ff69d22eadbb8f32b1258daaa5e2ca24d17e2393\n"
               "size 12345\n")

# Contract 1 example from AGENTS.md section 3.
def manifest(**over):
    m = {"schema_version": 1, "case_id": "case_001", "source": "TCIA <collection>", "modality": "CT",
         "structures": [
             {"id": "gallbladder", "mesh": "gallbladder.glb", "critical": False, "tissue": "soft",
              "origin": "auto"},
             {"id": "cystic_duct", "mesh": "cystic_duct.glb", "critical": True, "tissue": "duct",
              "origin": "hand_modeled"}]}
    m.update(over)
    return m


def glb_bytes(json_text='{"asset":{"version":"2.0"}}', length=None, magic=b"glTF", version=2):
    """A minimal binary glTF: 12-byte header plus one 4-byte-aligned JSON chunk."""
    payload = json_text.encode("utf-8")
    payload += b" " * (-len(payload) % 4)
    chunk = struct.pack("<II", len(payload), 0x4E4F534A) + payload
    total = 12 + len(chunk)
    return magic + struct.pack("<II", version, total if length is None else length) + chunk


def fake_run(lsof_out="", lsof_rc=1, missing=()):
    """Fake Context.run: canned (rc, out, err) per program. Never raises."""
    calls = []

    def run(argv, *a, **k):
        calls.append(list(argv))
        prog = os.path.basename(str(argv[0])) if argv else ""
        if prog in missing:
            return 127, "", f"{prog}: not found"
        if prog == "lsof":
            return lsof_rc, lsof_out, ""
        if prog == "git-lfs" or (prog == "git" and "lfs" in argv):
            return 0, "git-lfs/3.6.1 (GitHub; darwin arm64; go 1.23)\n", ""
        if prog == "git":
            if "status" in argv:
                return 0, "", ""
            if "rev-parse" in argv or "branch" in argv:
                return 0, "b/demo-readiness\n", ""
            if "rev-list" in argv:
                return 0, "0\t0\n", ""
            return 0, "", ""
        return 0, "", ""

    run.calls = calls
    return run


class FakeRepo:
    """Temp repo with AGENTS.md, contracts/ids.json, ProjectVersion.txt, assets/case_001,
    assets/instruments, unity/tools/samples (copied), and a fake Unity.app."""

    def __init__(self, root: Path, sessions=False, win_module=False, mac_module=True):
        self.root = root
        (root / "AGENTS.md").write_text("# fake\n")
        (root / "contracts").mkdir()
        (root / "contracts" / "ids.json").write_text(json.dumps(IDS))
        ps = root / "unity" / "ProjectSettings"
        ps.mkdir(parents=True)
        (ps / "ProjectVersion.txt").write_text(
            f"m_EditorVersion: {VERSION}\nm_EditorVersionWithRevision: {VERSION} ({CHANGESET})\n")
        case = root / "assets" / "case_001"
        case.mkdir(parents=True)
        (case / "manifest.json").write_text(json.dumps(manifest()))
        (case / "gallbladder.glb").write_bytes(glb_bytes())
        (case / "cystic_duct.glb").write_bytes(glb_bytes())
        inst = root / "assets" / "instruments" / "grasper"
        inst.mkdir(parents=True)
        (inst / "grasper_closed.glb").write_bytes(glb_bytes())
        samples = root / "unity" / "tools" / "samples"
        samples.mkdir(parents=True)
        for f in sorted((TOOLS / "samples").glob("*.jsonl")):
            shutil.copy2(f, samples / f.name)
        if sessions:
            (root / "sessions").mkdir()
        app = root / "_editor" / "Unity.app"
        (app / "Contents" / "MacOS").mkdir(parents=True)
        binary = app / "Contents" / "MacOS" / "Unity"
        binary.write_text("#!/bin/sh\n")
        binary.chmod(0o755)
        engines = app / "Contents" / "PlaybackEngines"
        engines.mkdir()
        if mac_module:
            (engines / "MacStandaloneSupport").mkdir()
        if win_module:
            (engines / "WindowsStandaloneSupport").mkdir()
        self.app = app

    def ctx(self, **over):
        kw = dict(repo=self.root, unity_app=self.app, run=fake_run(), platform="darwin")
        kw.update(over)
        return preflight.Context(**kw)


def snapshot(root: Path):
    out = []
    for dirpath, dirnames, filenames in os.walk(root):
        for name in dirnames + filenames:
            p = Path(dirpath) / name
            st = p.lstat()
            out.append((str(p.relative_to(root)), st.st_size if p.is_file() else -1, st.st_mtime_ns))
    return sorted(out)


def statuses(results):
    return [r.status for r in results]


def run_main(argv):
    buf = io.StringIO()
    with contextlib.redirect_stdout(buf), contextlib.redirect_stderr(io.StringIO()):
        code = preflight.main(argv)
    return code, buf.getvalue()


class TempRepoCase(unittest.TestCase):
    sessions = True

    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        root = Path(self._tmp.name).resolve() / "repo"
        root.mkdir()
        self.repo = FakeRepo(root, sessions=self.sessions)
        self.root = root

    def assert_fixes(self, results):
        for r in results:
            self.assertIn(r.status, preflight.STATUSES, r)
            self.assertIn(r.check, preflight.CHECK_NAMES, r)
            if r.status in ("FAIL", "WARN"):
                self.assertTrue(r.fix.strip(), f"{r.status} without a fix: {r}")


# ---- API shape ------------------------------------------------------------------------------

class ApiShape(unittest.TestCase):
    def test_check_names_and_order(self):
        self.assertEqual(preflight.CHECK_NAMES,
                         ["unity_editor", "build_modules", "python", "websockets", "lfs_glb",
                          "manifests", "port", "sessions_dir", "disk", "samples", "git"])
        self.assertEqual(list(preflight.CHECKS.keys()), preflight.CHECK_NAMES)
        self.assertEqual(preflight.STATUSES, ("PASS", "WARN", "FAIL"))

    def test_result_defaults(self):
        r = preflight.Result("disk", "PASS", "ok")
        self.assertEqual(r.fix, "")

    def test_run_cmd_missing_program_is_127(self):
        rc, out, err = preflight.run_cmd(["definitely-not-a-real-program-xyz"])
        self.assertEqual(rc, 127)


# ---- classify_glb -----------------------------------------------------------------------------

class ClassifyGlb(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.dir = Path(self._tmp.name)

    def write(self, name, data):
        p = self.dir / name
        p.write_bytes(data if isinstance(data, bytes) else data.encode())
        return p

    def test_ok(self):
        self.assertEqual(preflight.classify_glb(self.write("a.glb", glb_bytes()))[0], "ok")

    def test_ok_header_only(self):
        self.assertEqual(preflight.classify_glb(self.write("h.glb", b"glTF" + struct.pack("<II", 2, 12)))[0], "ok")

    def test_lfs_pointer(self):
        self.assertEqual(preflight.classify_glb(self.write("p.glb", LFS_POINTER))[0], "lfs_pointer")

    def test_bad_magic(self):
        self.assertEqual(preflight.classify_glb(self.write("m.glb", glb_bytes(magic=b"GLTX")))[0], "bad")

    def test_length_mismatch(self):
        self.assertEqual(preflight.classify_glb(self.write("l.glb", glb_bytes(length=9999)))[0], "bad")

    def test_truncated(self):
        self.assertEqual(preflight.classify_glb(self.write("t.glb", b"glT"))[0], "bad")

    def test_detail_is_string(self):
        status, detail = preflight.classify_glb(self.write("d.glb", glb_bytes(length=9999)))
        self.assertIsInstance(detail, str)


# ---- validate_manifest ------------------------------------------------------------------------

class ValidateManifest(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self._tmp.cleanup)
        self.case = Path(self._tmp.name) / "case_001"
        self.case.mkdir()
        for n in ("gallbladder.glb", "cystic_duct.glb"):
            (self.case / n).write_bytes(glb_bytes())

    def check(self, m):
        return preflight.validate_manifest(m, self.case, KNOWN_IDS)

    def struct_over(self, i, **over):
        m = manifest()
        m["structures"][i].update(over)
        return m

    def assert_error(self, m):
        errors, _ = self.check(m)
        self.assertTrue(errors, f"expected an error for {m}")

    def test_valid(self):
        errors, warnings = self.check(manifest())
        self.assertEqual(errors, [])
        self.assertEqual(warnings, [])

    def test_unknown_id(self):
        m = self.struct_over(0, id="spleen")
        (self.case / "gallbladder.glb").rename(self.case / "x.glb")
        m["structures"][0]["mesh"] = "x.glb"
        self.assert_error(m)

    def test_bad_tissue(self):
        self.assert_error(self.struct_over(0, tissue="muscle"))

    def test_bad_origin(self):
        self.assert_error(self.struct_over(1, origin="manual"))

    def test_non_bool_critical(self):
        self.assert_error(self.struct_over(1, critical="yes"))
        self.assert_error(self.struct_over(1, critical=1))

    def test_missing_mesh_file(self):
        (self.case / "cystic_duct.glb").unlink()
        self.assert_error(manifest())

    def test_case_id_mismatch(self):
        self.assert_error(manifest(case_id="case_002"))

    def test_schema_version(self):
        self.assert_error(manifest(schema_version=2))

    def test_duplicate_id(self):
        m = manifest()
        m["structures"][1]["id"] = "gallbladder"
        self.assert_error(m)

    def test_empty_structures(self):
        self.assert_error(manifest(structures=[]))

    def test_missing_source(self):
        m = manifest()
        del m["source"]
        self.assert_error(m)

    def test_extra_key_is_warning_only(self):
        errors, warnings = self.check(manifest(notes="hand checked"))
        self.assertEqual(errors, [])
        self.assertTrue(warnings)
        errors, warnings = self.check(self.struct_over(0, color="green"))
        self.assertEqual(errors, [])
        self.assertTrue(warnings)


# ---- port -------------------------------------------------------------------------------------

class Port(unittest.TestCase):
    def test_parse_lsof(self):
        self.assertEqual(preflight.parse_lsof("p123\ncUnity\np456\ncPython\n"),
                         [(123, "Unity"), (456, "Python")])

    def test_parse_lsof_empty(self):
        self.assertEqual(preflight.parse_lsof(""), [])

    def test_classify_free(self):
        r = preflight.classify_port([], 8765)
        self.assertEqual((r.check, r.status), ("port", "PASS"))

    def test_classify_unity(self):
        self.assertEqual(preflight.classify_port([(123, "Unity")], 8765).status, "PASS")

    def test_classify_python(self):
        r = preflight.classify_port([(456, "Python")], 8765)
        self.assertEqual(r.status, "WARN")
        self.assertTrue(r.fix)
        self.assertEqual(preflight.classify_port([(456, "python3.13")], 8765).status, "WARN")

    def test_classify_other(self):
        r = preflight.classify_port([(789, "nginx")], 8765)
        self.assertEqual(r.status, "FAIL")
        self.assertTrue(r.fix.strip())

    def test_check_uses_lsof(self):
        with tempfile.TemporaryDirectory() as d:
            ctx = preflight.Context(repo=Path(d), run=fake_run(lsof_out="p123\ncUnity\n", lsof_rc=0))
            res = preflight.CHECKS["port"](ctx)
            self.assertEqual(statuses(res), ["PASS"])
            self.assertTrue(any(os.path.basename(c[0]) == "lsof" for c in ctx.run.calls))
            ctx = preflight.Context(repo=Path(d), run=fake_run(lsof_out="p9\ncnginx\n", lsof_rc=0))
            self.assertEqual(statuses(preflight.CHECKS["port"](ctx)), ["FAIL"])


# ---- project version and editor path ----------------------------------------------------------

class EditorPaths(TempRepoCase):
    def test_read_project_version(self):
        self.assertEqual(preflight.read_project_version(self.root), (VERSION, CHANGESET))

    def test_read_project_version_real_repo(self):
        self.assertEqual(preflight.read_project_version(REPO_ROOT)[0], VERSION)

    def test_unity_app_path_darwin(self):
        self.assertEqual(preflight.unity_app_path(VERSION, platform="darwin"),
                         Path(f"/Applications/Unity/Hub/Editor/{VERSION}/Unity.app"))

    def test_unity_app_path_win32(self):
        p = str(preflight.unity_app_path(VERSION, platform="win32"))
        self.assertIn(VERSION, p)
        # The "app" on Windows is the Editor folder holding Unity.exe (Unity.app's counterpart);
        # returning the exe itself is accepted too.
        norm = p.replace("\\", "/")
        self.assertTrue(norm.startswith("C:/Program Files/Unity/Hub/Editor/"), p)
        self.assertTrue(norm.endswith(f"{VERSION}/Editor") or norm.endswith(f"{VERSION}/Editor/Unity.exe"), p)

    def test_unity_app_path_override(self):
        o = Path("/opt/custom/Unity.app")
        self.assertEqual(preflight.unity_app_path(VERSION, override=o, platform="darwin"), o)

    def test_unity_editor_present(self):
        self.assertEqual(statuses(preflight.CHECKS["unity_editor"](self.repo.ctx())), ["PASS"])

    def test_unity_editor_missing(self):
        res = preflight.CHECKS["unity_editor"](self.repo.ctx(unity_app=self.root / "nope" / "Unity.app"))
        self.assertIn("FAIL", statuses(res))
        self.assert_fixes(res)
        fail = [r for r in res if r.status == "FAIL"][0]
        self.assertIn("install", fail.fix)

    def test_build_modules_mac_only_warns(self):
        res = preflight.CHECKS["build_modules"](self.repo.ctx())
        self.assertIn("WARN", statuses(res))
        self.assertNotIn("FAIL", statuses(res))
        self.assertTrue(any("windows-mono" in r.fix for r in res if r.status == "WARN"))

    def test_build_modules_both_pass(self):
        (self.repo.app / "Contents" / "PlaybackEngines" / "WindowsStandaloneSupport").mkdir()
        self.assertEqual(set(statuses(preflight.CHECKS["build_modules"](self.repo.ctx()))), {"PASS"})

    def test_build_modules_host_missing_fails(self):
        (self.repo.app / "Contents" / "PlaybackEngines" / "MacStandaloneSupport").rmdir()
        res = preflight.CHECKS["build_modules"](self.repo.ctx())
        self.assertIn("FAIL", statuses(res))
        self.assert_fixes(res)


# ---- file checks on the fake repo -------------------------------------------------------------

class FileChecks(TempRepoCase):
    def test_load_known_ids(self):
        self.assertEqual(preflight.load_known_ids(self.root), KNOWN_IDS)

    def test_lfs_glb_all_real(self):
        res = preflight.CHECKS["lfs_glb"](self.repo.ctx())
        self.assertEqual(statuses(res), ["PASS"])

    def test_lfs_glb_pointer_fails(self):
        (self.root / "assets" / "case_001" / "cystic_duct.glb").write_text(LFS_POINTER)
        res = preflight.CHECKS["lfs_glb"](self.repo.ctx())
        fails = [r for r in res if r.status == "FAIL"]
        self.assertEqual(len(fails), 1)
        self.assertIn("git lfs pull", fails[0].fix)

    def test_lfs_glb_instruments_included(self):
        (self.root / "assets" / "instruments" / "grasper" / "grasper_closed.glb").write_bytes(b"junk")
        self.assertIn("FAIL", statuses(preflight.CHECKS["lfs_glb"](self.repo.ctx())))

    def test_manifests_pass_and_instruments_skipped(self):
        res = preflight.CHECKS["manifests"](self.repo.ctx())
        self.assertEqual(statuses(res), ["PASS"])

    def test_manifests_bad_case_fails_with_owner_fix(self):
        case2 = self.root / "assets" / "case_002"
        case2.mkdir()
        (case2 / "liver.glb").write_bytes(glb_bytes())
        (case2 / "manifest.json").write_text(json.dumps(
            {"schema_version": 1, "case_id": "case_002", "source": "x", "modality": "CT",
             "structures": [{"id": "liver", "mesh": "liver.glb", "critical": False,
                             "tissue": "organ", "origin": "auto"}]}))
        res = preflight.CHECKS["manifests"](self.repo.ctx())
        self.assertEqual(len(res), 2)
        self.assertEqual(sorted(statuses(res)), ["FAIL", "PASS"])
        fail = [r for r in res if r.status == "FAIL"][0]
        self.assertIn("owner A", fail.fix)

    def test_manifests_invalid_json_fails(self):
        (self.root / "assets" / "case_001" / "manifest.json").write_text("{not json")
        res = preflight.CHECKS["manifests"](self.repo.ctx())
        self.assertIn("FAIL", statuses(res))
        self.assert_fixes(res)

    def test_samples_pass(self):
        res = preflight.CHECKS["samples"](self.repo.ctx())
        self.assertEqual(len(res), len(list((TOOLS / "samples").glob("*.jsonl"))))
        self.assertEqual(set(statuses(res)), {"PASS"})

    def test_samples_corrupted_fails(self):
        p = self.root / "unity" / "tools" / "samples" / "s_sample_peg.jsonl"
        lines = [ln for ln in p.read_text().splitlines(True) if '"task_end"' not in ln]
        p.write_text("".join(lines))
        res = preflight.CHECKS["samples"](self.repo.ctx())
        fails = [r for r in res if r.status == "FAIL"]
        self.assertEqual(len(fails), 1)
        self.assertIn("validate_session.py", fails[0].fix)
        self.assertIn("s_sample_peg.jsonl", fails[0].fix + fails[0].detail)

    def test_sessions_dir_present(self):
        self.assertEqual(statuses(preflight.CHECKS["sessions_dir"](self.repo.ctx())), ["PASS"])

    def test_disk_pass_and_fail(self):
        self.assertEqual(statuses(preflight.CHECKS["disk"](self.repo.ctx(min_free_gb=0.0))), ["PASS"])
        res = preflight.CHECKS["disk"](self.repo.ctx(min_free_gb=1e9))
        self.assertEqual(statuses(res), ["FAIL"])
        self.assert_fixes(res)

    def test_python_and_websockets(self):
        for name in ("python", "websockets"):
            res = preflight.CHECKS[name](self.repo.ctx())
            self.assertTrue(res)
            self.assert_fixes(res)

    def test_git_with_fake_runner(self):
        res = preflight.CHECKS["git"](self.repo.ctx())
        self.assertTrue(res)
        self.assert_fixes(res)

    def test_git_never_mutates(self):
        ctx = self.repo.ctx()
        preflight.run_checks(ctx)
        for call in ctx.run.calls:
            if os.path.basename(call[0]) == "git":
                for bad in ("fetch", "pull", "push", "commit", "reset", "checkout", "switch",
                            "stash", "merge", "add"):
                    self.assertNotIn(bad, call[1:], call)

    def test_all_checks_every_warn_and_fail_has_fix(self):
        res = preflight.run_checks(self.repo.ctx(run=fake_run(lsof_out="p9\ncnginx\n", lsof_rc=0)))
        self.assertEqual({r.check for r in res}, set(preflight.CHECK_NAMES))
        self.assertIn("FAIL", statuses(res))   # nginx on the port
        self.assert_fixes(res)


class SessionsMissing(TempRepoCase):
    sessions = False

    def test_sessions_dir_missing_warns_and_creates_nothing(self):
        res = preflight.CHECKS["sessions_dir"](self.repo.ctx())
        self.assertEqual(statuses(res), ["WARN"])
        self.assertIn("mkdir -p", res[0].fix)
        self.assertIn("sessions", res[0].fix)
        self.assertFalse((self.root / "sessions").exists())


# ---- run_checks, format_table, main ------------------------------------------------------------

class Runner(TempRepoCase):
    def test_crashing_check_becomes_fail(self):
        def boom(ctx):
            raise RuntimeError("kaboom")
        with mock.patch.dict(preflight.CHECKS, {"disk": boom}):
            res = preflight.run_checks(self.repo.ctx(), only=["disk"])
        self.assertEqual(len(res), 1)
        self.assertEqual((res[0].check, res[0].status), ("disk", "FAIL"))
        self.assertIn("check crashed", res[0].detail)
        self.assertIn("kaboom", res[0].detail)

    def test_only_and_skip(self):
        res = preflight.run_checks(self.repo.ctx(), only=["disk", "manifests"])
        self.assertEqual({r.check for r in res}, {"disk", "manifests"})
        res = preflight.run_checks(self.repo.ctx(), skip=["git", "port", "unity_editor"])
        self.assertTrue({r.check for r in res}.isdisjoint({"git", "port", "unity_editor"}))

    def test_format_table_pass(self):
        t = preflight.format_table([preflight.Result("disk", "PASS", "120 GB free"),
                                    preflight.Result("python", "WARN", "3.11", "brew install python@3.13")])
        lines = t.rstrip("\n").splitlines()
        self.assertTrue(lines[0].startswith("CHECK"))
        self.assertIn("STATUS", lines[0])
        self.assertIn("DETAIL", lines[0])
        self.assertTrue(lines[1].startswith("disk"))
        self.assertEqual(lines[1].split()[:2], ["disk", "PASS"])
        self.assertIn("  fix [python]: brew install python@3.13", lines)
        self.assertEqual(lines[-1], "PREFLIGHT PASS")

    def test_format_table_fail(self):
        t = preflight.format_table([preflight.Result("disk", "FAIL", "1 GB free", "free some disk"),
                                    preflight.Result("port", "WARN", "python", "lsof -nP -iTCP:8765")])
        last = t.rstrip("\n").splitlines()[-1]
        self.assertTrue(last.startswith("PREFLIGHT FAIL ("), last)
        self.assertIn("1 failed", last)
        self.assertIn("1 warning", last)
        self.assertIn("  fix [disk]: free some disk", t)

    def test_main_unknown_check_is_2(self):
        self.assertEqual(run_main(["--repo", str(self.root), "--only", "nope"])[0], 2)
        self.assertEqual(run_main(["--only", "nope"])[0], 2)

    def test_main_bad_repo_is_2(self):
        self.assertEqual(run_main(["--repo", str(self.root / "missing")])[0], 2)
        (self.root / "AGENTS.md").unlink()
        self.assertEqual(run_main(["--repo", str(self.root)])[0], 2)

    def test_main_pass_exit_0(self):
        code, out = run_main(["--repo", str(self.root), "--only", "lfs_glb", "manifests", "samples",
                              "sessions_dir"])
        self.assertEqual(code, 0, out)
        self.assertEqual(out.rstrip("\n").splitlines()[-1], "PREFLIGHT PASS")

    def test_main_fail_exit_1(self):
        (self.root / "assets" / "case_001" / "gallbladder.glb").write_text(LFS_POINTER)
        code, out = run_main(["--repo", str(self.root), "--only", "lfs_glb"])
        self.assertEqual(code, 1, out)
        self.assertIn("PREFLIGHT FAIL (", out)
        code, _ = run_main(["--repo", str(self.root), "--only", "disk", "--min-free-gb", "1e9"])
        self.assertEqual(code, 1)

    def test_main_json(self):
        code, out = run_main(["--repo", str(self.root), "--only", "manifests", "--json"])
        self.assertEqual(code, 0, out)
        data = json.loads(out)
        self.assertIsInstance(data, list)
        self.assertEqual({"check", "status", "detail", "fix"} - set(data[0]), set())

    def test_main_changes_nothing(self):
        before = snapshot(self.root)
        run_main(["--repo", str(self.root)])
        run_main(["--repo", str(self.root), "--json"])
        self.assertEqual(snapshot(self.root), before)


class ChangesNothingNoSessions(TempRepoCase):
    sessions = False

    def test_main_does_not_create_sessions(self):
        before = snapshot(self.root)
        run_main(["--repo", str(self.root)])
        self.assertEqual(snapshot(self.root), before)
        self.assertFalse((self.root / "sessions").exists())


# ---- end to end on the real repo ---------------------------------------------------------------

class EndToEnd(unittest.TestCase):
    def test_real_repo_file_checks(self):
        p = subprocess.run([sys.executable, str(TOOLS / "preflight.py"), "--only", "lfs_glb", "manifests",
                            "samples", "--json"], cwd=REPO_ROOT, capture_output=True, text=True, timeout=120)
        self.assertEqual(p.returncode, 0, p.stdout + p.stderr)
        data = json.loads(p.stdout)
        self.assertTrue(data)
        self.assertEqual({d["check"] for d in data}, {"lfs_glb", "manifests", "samples"})
        self.assertNotIn("FAIL", [d["status"] for d in data])


if __name__ == "__main__":
    unittest.main()
