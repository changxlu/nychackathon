"""Tests for unity/tools/check_chole_steps.py. Run from the repo root:

    python3 -m unittest unity/tools/tests/test_check_chole_steps.py -v

Standard library only. Sessions are built in the test, header first.
"""
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

TOOLS = Path(__file__).resolve().parents[1]
REPO_ROOT = TOOLS.parents[1]
sys.path.insert(0, str(TOOLS))

import check_chole_steps as ccs  # noqa: E402
import gen_chole_session  # noqa: E402

SCRIPT = TOOLS / "check_chole_steps.py"


def header(**over):
    h = {"schema_version": 1, "session_id": "s_0001", "user_id": "u_01",
         "task_id": "chole_cvs", "case_id": "case_001", "mode": "practice"}
    h.update(over)
    return h


def ev(t, name, tool=None):
    o = {"t": t, "event": name}
    if tool is not None:
        o["tool"] = tool
    return o


def step(t, name):
    return ev(t, "step_complete:" + name)


def pose(t, tool="hook"):
    return {"t": t, "tool": tool, "pos": [0.01, 0.12, -0.03], "rot": [0, 0, 0, 1],
            "jaw": 1.0, "contact": None, "force": None}


def clean_events():
    """All eight steps, written the way the Unity parts write them."""
    return [
        ev(0.0, "task_start"),
        pose(0.0), pose(0.033),
        step(5.0, "retract_gallbladder"),
        step(20.0, "clear_triangle"),
        step(30.0, "expose_cystic_plate"),
        step(31.5, "critical_view"),
        ev(40.0, "clip_placed:cystic_duct", "clip_applier"),
        ev(42.0, "clip_placed:cystic_duct", "clip_applier"),
        step(42.0, "clip_duct"),
        ev(50.0, "clip_placed:cystic_artery", "clip_applier"),
        ev(52.0, "clip_placed:cystic_artery", "clip_applier"),
        step(52.0, "clip_artery"),
        ev(60.0, "cut:cystic_duct", "scissors"),
        step(60.0, "divide_duct"),
        ev(70.0, "cut:cystic_artery", "scissors"),
        step(70.0, "divide_artery"),
        ev(70.017, "task_end"),
    ]


def lines(events, **hdr):
    return [json.dumps(header(**hdr))] + [json.dumps(o) for o in events]


def replace(events, old_name, new):
    """Copy of events with the first event named old_name replaced by new (or removed if None)."""
    out, done = [], False
    for o in events:
        if not done and o.get("event") == old_name:
            done = True
            if new is not None:
                out.append(new)
            continue
        out.append(o)
    assert done, old_name
    return out


def check(events, **kw):
    return ccs.check_lines(lines(events), **kw)


def messages(pairs):
    return " | ".join(m for _, m in pairs)


class CleanSessions(unittest.TestCase):
    def test_clean_session_passes(self):
        r = check(clean_events())
        self.assertIsNone(r.fatal)
        self.assertEqual(r.errors, [], messages(r.errors))
        self.assertEqual(r.warnings, [], messages(r.warnings))
        self.assertTrue(r.ok)
        self.assertEqual(r.step_times["critical_view"], 31.5)
        self.assertEqual(set(r.step_times), set(ccs.STEPS))
        self.assertEqual(r.notes, [])  # the repo's contracts files are read, nothing to report

    def test_assessed_mode_is_fine(self):
        r = ccs.check_lines(lines(clean_events(), mode="assessed"))
        self.assertEqual(r.errors, [], messages(r.errors))
        self.assertEqual(r.warnings, [])
        self.assertEqual(r.mode, "assessed")

    def test_steps_in_another_order_are_fine(self):
        evs = clean_events()
        # artery clipped and divided before the duct
        evs = [o for o in evs if not o.get("event", "").startswith(("clip_placed:", "cut:")) and o.get("event") not in
               ("step_complete:clip_duct", "step_complete:clip_artery", "step_complete:divide_duct",
                "step_complete:divide_artery", "task_end")]
        evs += [ev(40.0, "clip_placed:cystic_artery", "clip_applier"), ev(41.0, "clip_placed:cystic_artery", "clip_applier"),
                step(41.0, "clip_artery"), ev(45.0, "cut:cystic_artery", "scissors"), step(45.0, "divide_artery"),
                ev(50.0, "clip_placed:cystic_duct", "clip_applier"), ev(51.0, "clip_placed:cystic_duct", "clip_applier"),
                step(51.0, "clip_duct"), ev(55.0, "cut:cystic_duct", "scissors"), step(55.0, "divide_duct"),
                ev(55.033, "task_end")]
        r = check(evs)
        self.assertEqual(r.errors, [], messages(r.errors))
        self.assertEqual(r.warnings, [])


class StepErrors(unittest.TestCase):
    def assertError(self, r, *fragments):
        text = messages(r.errors)
        self.assertTrue(r.errors, "expected an error")
        for f in fragments:
            self.assertIn(f, text)

    def test_duplicate_step_is_an_error(self):
        evs = clean_events()
        evs.insert(5, step(21.0, "clear_triangle"))
        r = check(evs)
        self.assertError(r, "'clear_triangle' written twice")
        self.assertEqual(r.step_times["clear_triangle"], 20.0)  # the first line counts

    def test_unknown_step_is_an_error(self):
        evs = clean_events()
        evs.insert(3, step(4.0, "close_skin"))
        self.assertError(check(evs), "unknown step 'close_skin'")

    def test_step_line_with_tool_key_is_an_error(self):
        evs = replace(clean_events(), "step_complete:clear_triangle",
                      ev(20.0, "step_complete:clear_triangle", "hook"))
        self.assertError(check(evs), "has a 'tool' key")

    def test_clip_duct_with_one_clip_is_an_error(self):
        evs = replace(clean_events(), "clip_placed:cystic_duct", None)
        r = check(evs)
        self.assertError(r, "clip_duct at t=42.000 needs at least 2 clip_placed:cystic_duct", "found 1")

    def test_clip_after_the_step_does_not_count(self):
        evs = replace(clean_events(), "clip_placed:cystic_duct", None)
        evs.insert(evs.index(step(42.0, "clip_duct")) + 1, ev(43.0, "clip_placed:cystic_duct", "clip_applier"))
        self.assertError(check(evs), "clip_duct", "found 1")

    def test_divide_duct_without_a_cut_at_the_same_t_is_an_error(self):
        evs = replace(clean_events(), "step_complete:divide_duct", step(62.0, "divide_duct"))
        self.assertError(check(evs), "divide_duct at t=62.000 has no cut:cystic_duct at the same t")

    def test_divide_duct_after_a_hook_cut_is_an_error(self):
        evs = replace(clean_events(), "cut:cystic_duct", ev(60.0, "cut:cystic_duct", "hook"))
        self.assertError(check(evs), "has tool 'hook'", "'scissors' cut")

    def test_divide_duct_needs_two_clips(self):
        evs = replace(clean_events(), "clip_placed:cystic_duct", None)
        evs = replace(evs, "step_complete:clip_duct", None)
        r = check(evs)
        self.assertError(r, "divide_duct at t=60.000 needs at least 2 clip_placed:cystic_duct", "found 1")

    def test_critical_view_too_soon_after_the_patch_steps_is_an_error(self):
        evs = replace(clean_events(), "step_complete:critical_view", step(30.5, "critical_view"))
        self.assertError(check(evs), "critical_view at t=30.500 is 0.500 s after")

    def test_critical_view_inside_the_frame_tolerance_is_fine(self):
        evs = replace(clean_events(), "step_complete:critical_view", step(30.95, "critical_view"))
        self.assertEqual(check(evs).errors, [])

    def test_hold_s_is_a_parameter(self):
        evs = replace(clean_events(), "step_complete:critical_view", step(31.5, "critical_view"))
        self.assertError(check(evs, hold_s=2.0), "critical_view")
        self.assertEqual(check(evs, hold_s=0.5).errors, [])

    def test_critical_view_without_a_patch_step_is_an_error(self):
        evs = replace(clean_events(), "step_complete:expose_cystic_plate", None)
        self.assertError(check(evs), "needs expose_cystic_plate written at or before it")

    def test_clip_placed_with_tool_scissors_is_an_error(self):
        evs = replace(clean_events(), "clip_placed:cystic_duct", ev(40.0, "clip_placed:cystic_duct", "scissors"))
        r = check(evs)
        self.assertError(r, "has tool 'scissors'", "carry tool 'clip_applier'")
        self.assertEqual(len(r.errors), 1, messages(r.errors))  # no cascade into clip_duct

    def test_clip_placed_on_an_unknown_id_is_an_error(self):
        evs = clean_events()
        evs.insert(7, ev(39.0, "clip_placed:not_an_id", "clip_applier"))
        self.assertError(check(evs), "unknown structure ID 'not_an_id'")

    def test_cut_on_an_unknown_id_is_an_error(self):
        evs = clean_events()
        evs.insert(7, ev(39.0, "cut:not_an_id", "scissors"))
        self.assertError(check(evs), "unknown structure ID 'not_an_id'")

    def test_event_without_numeric_t_is_an_error(self):
        evs = clean_events()
        evs.insert(3, {"t": "soon", "event": "step_complete:retract_gallbladder"})
        self.assertError(check(evs), "no finite numeric 't'")


class WarningsAndNotes(unittest.TestCase):
    def test_task_end_two_seconds_after_the_second_cut_is_a_warning(self):
        evs = replace(clean_events(), "task_end", ev(72.0, "task_end"))
        r = check(evs)
        self.assertEqual(r.errors, [])
        self.assertEqual(len(r.warnings), 1)
        self.assertIn("task_end at t=72.000 is 2.000 s after both tubes were cut", r.warnings[0][1])

    def test_missing_task_end_is_a_note(self):
        r = check(replace(clean_events(), "task_end", None))
        self.assertEqual(r.errors, [])
        self.assertTrue(any("no task_end" in n for n in r.notes), r.notes)

    def test_critical_view_before_retraction_is_a_warning(self):
        evs = replace(clean_events(), "step_complete:retract_gallbladder", None)
        evs.insert(evs.index(step(31.5, "critical_view")) + 1, step(33.0, "retract_gallbladder"))
        r = check(evs)
        self.assertEqual(r.errors, [])
        self.assertIn("comes before retract_gallbladder", messages(r.warnings))

    def test_flawed_session_has_notes_and_no_errors(self):
        evs = [ev(0.0, "task_start"), pose(0.0),
               step(5.0, "retract_gallbladder"),
               ev(20.0, "clip_placed:cystic_duct", "clip_applier"),
               ev(25.0, "cut:cystic_duct", "scissors"),
               ev(40.0, "task_end")]
        r = check(evs)
        self.assertEqual(r.errors, [], messages(r.errors))
        self.assertEqual(r.warnings, [])
        text = " | ".join(r.notes)
        self.assertIn("with no step_complete:divide_duct", text)
        self.assertIn("clip_placed line(s) with step_complete:critical_view absent", text)
        self.assertIn("scissors cut line(s) with step_complete:critical_view absent", text)
        self.assertEqual(r.summary().count("missing"), 7)

    def test_wrong_structure_is_a_note(self):
        evs = clean_events()
        evs.insert(len(evs) - 1, ev(70.0, "cut:common_bile_duct", "scissors"))
        r = check(evs)
        self.assertEqual(r.errors, [])
        self.assertIn("cut:common_bile_duct x1", " | ".join(r.notes))

    def test_clip_before_critical_view_is_a_note(self):
        evs = clean_events()
        evs.insert(4, ev(10.0, "clip_placed:cystic_artery", "clip_applier"))
        r = check(evs)
        self.assertEqual(r.errors, [])
        self.assertIn("1 clip_placed line(s) before step_complete:critical_view", " | ".join(r.notes))

    def test_notes_use_no_scoring_words(self):
        evs = [ev(0.0, "task_start"), ev(20.0, "clip_placed:cystic_duct", "clip_applier"),
               ev(25.0, "cut:cystic_duct", "scissors"), ev(26.0, "cut:liver", "scissors")]
        r = check(evs)
        text = " ".join(r.notes).lower()
        for word in ("score", "pass", "fail", "grade", "certif", "competen"):
            self.assertNotIn(word, text)


class NamesFromContracts(unittest.TestCase):
    def test_repo_task_file_matches_the_built_in_steps(self):
        steps, note = ccs.load_steps()
        self.assertIsNone(note)
        self.assertEqual(steps, ccs.STEPS)

    def test_repo_ids_match_the_built_in_structures(self):
        ids, note = ccs.load_structures()
        self.assertIsNone(note)
        self.assertEqual(ids, set(ccs.STRUCTURES))

    def test_missing_contract_files_fall_back_with_notes(self):
        with tempfile.TemporaryDirectory() as d:
            with mock.patch.object(ccs, "DEFAULT_TASK_FILE", Path(d) / "none.json"), \
                    mock.patch.object(ccs, "DEFAULT_IDS_FILE", Path(d) / "none_ids.json"):
                r = check(clean_events())
        self.assertEqual(r.errors, [])
        self.assertEqual(len(r.notes), 2, r.notes)
        self.assertTrue(r.notes[0].startswith("no task file"))
        self.assertTrue(r.notes[1].startswith("no ids file"))

    def test_explicit_lists_are_used(self):
        r = check(clean_events(), steps=["retract_gallbladder"], structures=["cystic_duct"])
        text = messages(r.errors)
        self.assertIn("unknown step 'clear_triangle'", text)
        self.assertIn("unknown structure ID 'cystic_artery'", text)


class Fatal(unittest.TestCase):
    def test_non_chole_header_is_fatal(self):
        r = ccs.check_lines(lines(clean_events(), task_id="fls_peg_transfer", case_id="case_000"))
        self.assertIsNotNone(r.fatal)
        self.assertFalse(r.ok)

    def test_bad_json_is_fatal(self):
        ls = lines(clean_events())
        ls[4] = ls[4][:-1]
        r = ccs.check_lines(ls)
        self.assertEqual(r.fatal[0], 5)
        self.assertIn("invalid JSON", r.fatal[1])

    def test_missing_header_is_fatal(self):
        r = ccs.check_lines([json.dumps(o) for o in clean_events()])
        self.assertIn("not the session header", r.fatal[1])


class Cli(unittest.TestCase):
    def run_cli(self, events_or_text, *args, **hdr):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "s.jsonl"
            text = events_or_text if isinstance(events_or_text, str) else "\n".join(lines(events_or_text, **hdr)) + "\n"
            p.write_text(text, encoding="utf-8")
            return subprocess.run([sys.executable, str(SCRIPT), str(p), *args],
                                  capture_output=True, text=True, timeout=60)

    def test_clean_session_exit_0_with_summary(self):
        proc = self.run_cli(clean_events())
        self.assertEqual(proc.returncode, 0, proc.stdout + proc.stderr)
        last = proc.stdout.strip().splitlines()[-1]
        self.assertTrue(last.startswith("OK: "), last)
        self.assertIn("retract_gallbladder t=5.000", last)
        self.assertIn("divide_artery t=70.000", last)

    def test_errors_exit_1_in_the_file_line_format(self):
        evs = replace(clean_events(), "step_complete:divide_duct", step(62.0, "divide_duct"))
        proc = self.run_cli(evs)
        self.assertEqual(proc.returncode, 1, proc.stdout + proc.stderr)
        self.assertRegex(proc.stdout, r"s\.jsonl:\d+: error: divide_duct")
        self.assertTrue(proc.stdout.strip().splitlines()[-1].startswith("ERRORS: "))

    def test_warning_and_note_lines(self):
        evs = replace(clean_events(), "task_end", ev(72.0, "task_end"))
        evs.insert(4, ev(10.0, "clip_placed:cystic_artery", "clip_applier"))
        proc = self.run_cli(evs)
        self.assertEqual(proc.returncode, 0, proc.stdout + proc.stderr)
        self.assertRegex(proc.stdout, r"s\.jsonl:\d+: warning: task_end")
        self.assertIn("NOTE: 1 clip_placed line(s) before", proc.stdout)

    def test_missing_step_shows_missing_in_summary(self):
        proc = self.run_cli(replace(clean_events(), "step_complete:divide_artery", None))
        self.assertEqual(proc.returncode, 0, proc.stdout + proc.stderr)
        self.assertIn("divide_artery missing", proc.stdout.strip().splitlines()[-1])

    def test_non_chole_header_exit_2(self):
        proc = self.run_cli([ev(0.0, "task_start"), ev(1.0, "task_end")],
                            task_id="fls_peg_transfer", case_id="case_000")
        self.assertEqual(proc.returncode, 2, proc.stdout + proc.stderr)
        self.assertIn("chole_cvs", proc.stderr)

    def test_bad_json_exit_2(self):
        proc = self.run_cli(json.dumps(header()) + "\n{not json\n")
        self.assertEqual(proc.returncode, 2, proc.stdout + proc.stderr)
        self.assertIn(":2: error: invalid JSON", proc.stderr)

    def test_unreadable_file_exit_2(self):
        proc = subprocess.run([sys.executable, str(SCRIPT), str(TOOLS / "no_such_session.jsonl")],
                              capture_output=True, text=True, timeout=60)
        self.assertEqual(proc.returncode, 2, proc.stdout + proc.stderr)

    def test_gzip_session(self):
        import gzip
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "s.jsonl.gz"
            with gzip.open(p, "wt", encoding="utf-8") as f:
                f.write("\n".join(lines(clean_events())) + "\n")
            r = ccs.check_file(p)
            self.assertEqual(r.errors, [], messages(r.errors))
            bad = Path(d) / "bad.jsonl.gz"
            bad.write_bytes(b"not gzip")
            proc = subprocess.run([sys.executable, str(SCRIPT), str(bad)], capture_output=True, text=True, timeout=60)
        self.assertEqual(proc.returncode, 2, proc.stdout + proc.stderr)

    def test_task_file_and_hold_options(self):
        with tempfile.TemporaryDirectory() as d:
            tf = Path(d) / "chole_cvs.json"
            tf.write_text(json.dumps({"schema_version": 1, "task_id": "chole_cvs", "steps": ccs.STEPS}),
                          encoding="utf-8")
            proc = self.run_cli(clean_events(), "--task-file", str(tf), "--hold-s", "2.0")
        self.assertEqual(proc.returncode, 1, proc.stdout + proc.stderr)
        self.assertIn("error: critical_view", proc.stdout)


class GeneratorSession(unittest.TestCase):
    def test_generator_clean_session_runs(self):
        r = ccs.check_lines(gen_chole_session.generate_lines(scenario="clean"))
        self.assertIsInstance(r, ccs.Result)
        print(f"\n[gen_chole_session clean] fatal={r.fatal} errors={len(r.errors)} warnings={len(r.warnings)} "
              f"notes={len(r.notes)}", file=sys.stderr)
        for ln, msg in r.errors + r.warnings:
            print(f"  line {ln}: {msg}", file=sys.stderr)
        for msg in r.notes:
            print(f"  NOTE: {msg}", file=sys.stderr)


if __name__ == "__main__":
    unittest.main()


class ReviewRules(unittest.TestCase):
    """Rules added after the PR 125 review: divide on a later cut, and steps after task_end."""

    HEAD = {"schema_version": 1, "session_id": "s", "user_id": "u", "task_id": "chole_cvs",
            "case_id": "case_001", "mode": "practice"}

    def errs(self, body):
        import json as _json
        r = ccs.check_lines([_json.dumps(x) for x in [self.HEAD] + body])
        return [m for _, m in r.errors]

    def test_divide_on_a_later_cut_is_an_error(self):
        e = self.errs([{"t": 1, "event": "clip_placed:cystic_duct", "tool": "clip_applier"},
                       {"t": 2, "event": "clip_placed:cystic_duct", "tool": "clip_applier"},
                       {"t": 3, "event": "cut:cystic_duct", "tool": "scissors"},
                       {"t": 4, "event": "cut:cystic_duct", "tool": "scissors"},
                       {"t": 4, "event": "step_complete:divide_duct"}])
        self.assertTrue(any("later scissors cut" in m for m in e), e)

    def test_step_after_task_end_is_an_error(self):
        e = self.errs([{"t": 1, "event": "step_complete:retract_gallbladder"}, {"t": 2, "event": "task_end"},
                       {"t": 3, "event": "step_complete:critical_view"}])
        self.assertTrue(any("after task_end" in m for m in e), e)
