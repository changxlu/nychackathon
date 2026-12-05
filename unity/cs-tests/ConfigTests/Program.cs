// Test runner for SurgSim.Config (task files, site profiles). No test framework, so it restores offline.
//   ./config-tests.sh   (or: dotnet run --project ConfigTests, from unity/cs-tests)
// Prints PASS/FAIL per case and ends with "CONFIG TESTS PASS" or "CONFIG TESTS FAIL (n)". Exit 0 or 1.
// Temp folders: env SURGSIM_TEST_TMP if set, else <system temp>/surgsim-config-tests. A fresh subfolder is
// created per run and deleted at the end.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using SurgSim.Config;

namespace SurgSim.Config.Tests
{
    internal static class Program
    {
        static int _failed;
        static int _passed;
        static string _tasksDir;   // fixture folder with C's two task files
        static string _tmp;        // this run's temp folder

        static int Main()
        {
            // A comma-decimal culture would break naive number parsing.
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");

            _tasksDir = FindFixtures();
            if (_tasksDir == null)
            {
                Console.WriteLine("CONFIG TESTS FAIL (harness: fixtures/config/tasks not found above " + Directory.GetCurrentDirectory() + ")");
                return 1;
            }
            string tmpBase = Environment.GetEnvironmentVariable("SURGSIM_TEST_TMP");
            if (string.IsNullOrEmpty(tmpBase)) tmpBase = Path.Combine(Path.GetTempPath(), "surgsim-config-tests");
            _tmp = Path.Combine(tmpBase, "run_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(_tmp);

            try
            {
                TestJson();
                TestTaskFixtures();
                TestTaskErrors();
                TestTaskWarnings();
                TestProfiles();
            }
            catch (Exception e)
            {
                Fail("harness", "unexpected " + e.GetType().Name + ": " + e.Message);
            }
            finally
            {
                try { Directory.Delete(_tmp, true); } catch (Exception e) { Console.WriteLine("note: could not delete " + _tmp + ": " + e.Message); }
            }

            Console.WriteLine("passed=" + _passed + " failed=" + _failed);
            if (_failed == 0) { Console.WriteLine("CONFIG TESTS PASS"); return 0; }
            Console.WriteLine("CONFIG TESTS FAIL (" + _failed + ")");
            return 1;
        }

        // ---------- harness ----------

        static void Pass(string name) { _passed++; Console.WriteLine("PASS " + name); }
        static void Fail(string name, string detail) { _failed++; Console.WriteLine("FAIL " + name + "\n     " + detail); }

        static void Check(string name, bool ok, string detail = "")
        {
            if (ok) Pass(name); else Fail(name, detail);
        }

        static void Eq<T>(string name, T expected, T actual)
        {
            if (EqualityComparer<T>.Default.Equals(expected, actual)) Pass(name);
            else Fail(name, "expected: " + Show(expected) + "\n     actual:   " + Show(actual));
        }

        static string Show(object o) { return o == null ? "null" : Convert.ToString(o, CultureInfo.InvariantCulture); }

        /// <summary>The action must throw ConfigException whose message contains every given fragment.</summary>
        static void Throws(string name, Action a, params string[] fragments)
        {
            try
            {
                a();
                Fail(name, "no exception; expected ConfigException containing: " + string.Join(" | ", fragments));
            }
            catch (ConfigException e)
            {
                foreach (string f in fragments)
                {
                    if (e.Message.IndexOf(f, StringComparison.Ordinal) < 0)
                    {
                        Fail(name, "message lacks '" + f + "'\n     message:  " + e.Message);
                        return;
                    }
                }
                Pass(name);
            }
            catch (Exception e)
            {
                Fail(name, "wrong exception " + e.GetType().Name + ": " + e.Message);
            }
        }

        static bool AnyContains(IReadOnlyList<string> list, string fragment)
        {
            foreach (string s in list) if (s.IndexOf(fragment, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        static string FindFixtures()
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                var d = new DirectoryInfo(start);
                while (d != null)
                {
                    string c = Path.Combine(d.FullName, "fixtures", "config", "tasks");
                    if (File.Exists(Path.Combine(c, "fls_peg_transfer.json"))) return c;
                    d = d.Parent;
                }
            }
            return null;
        }

        static string NewDir(string label)
        {
            string d = Path.Combine(_tmp, label);
            Directory.CreateDirectory(d);
            return d;
        }

        /// <summary>A task file with sensible defaults; pass a fragment to replace one part.</summary>
        static string TaskJson(string schema = "1", string taskId = "\"fls_peg_transfer\"",
                               string steps = "[\"transfer_out\",\"transfer_back\"]",
                               string metrics = "{\"time_s\":{\"target\":48,\"source\":\"src\"}}", string extra = "")
        {
            var parts = new List<string>();
            if (schema != null) parts.Add("\"schema_version\":" + schema);
            if (taskId != null) parts.Add("\"task_id\":" + taskId);
            if (steps != null) parts.Add("\"steps\":" + steps);
            if (metrics != null) parts.Add("\"metrics\":" + metrics);
            if (extra.Length > 0) parts.Add(extra);
            return "{" + string.Join(",", parts) + "}";
        }

        static TaskDefinition ParseTask(string json, string expected = "fls_peg_transfer")
        {
            return TaskDefinition.Parse(json, expected, "test.json");
        }

        // ---------- JSON reader ----------

        static void TestJson()
        {
            var o = ConfigJson.Parse("{\"a\":1.5,\"b\":[true,null,\"x\"],\"c\":{}}") as Dictionary<string, object>;
            Check("json: object parses to a dictionary", o != null);
            if (o != null)
            {
                Eq("json: number is double, invariant culture", 1.5, o["a"] is double d ? d : double.NaN);
                var arr = o["b"] as List<object>;
                Check("json: array is List<object> with bool, null, string",
                      arr != null && arr.Count == 3 && arr[0] is bool && arr[1] == null && (arr[2] as string) == "x");
            }
            Throws("json: malformed (unterminated object) names line and col", () => ConfigJson.Parse("{\"a\":1,"), "line 1", "col");
            Throws("json: duplicate key", () => ConfigJson.Parse("{\"a\":1,\"a\":2}"), "duplicate key 'a'");
            Throws("json: trailing garbage", () => ConfigJson.Parse("{} x"), "after the JSON value");
            Throws("json: trailing comma rejected", () => ConfigJson.Parse("[1,]"), "line 1");
            Throws("json: comment rejected", () => ConfigJson.Parse("// c\n{}"), "line 1");
            Throws("json: line number on second line", () => ConfigJson.Parse("{\n  \"a\": ?\n}"), "line 2");
        }

        // ---------- positive: C's real task files ----------

        static void TestTaskFixtures()
        {
            TaskDefinition peg = null;
            try { peg = TaskDefinition.LoadFile(Path.Combine(_tasksDir, "fls_peg_transfer.json"), "fls_peg_transfer"); Pass("task fls_peg_transfer fixture loads"); }
            catch (Exception e) { Fail("task fls_peg_transfer fixture loads", e.Message); }
            if (peg != null)
            {
                Eq("peg: task_id", "fls_peg_transfer", peg.TaskId);
                Eq("peg: steps", "transfer_out,transfer_back", string.Join(",", peg.Steps));
                Eq("peg: metric names in file order", "time_s,drops,path_m,critical_contacts", string.Join(",", peg.MetricNames));
                MetricSpec t = peg.Metrics["time_s"];
                Eq("peg: time_s target 48", (double?)48, t.Target);
                Eq("peg: time_s max 300", (double?)300, t.Max);
                Check("peg: time_s has source and pass line", !string.IsNullOrWhiteSpace(t.Source) && t.HasPassLine);
                MetricSpec dr = peg.Metrics["drops"];
                Eq("peg: drops max 0", (double?)0, dr.Max);
                Check("peg: drops no target, sourced, pass line", dr.Target == null && !string.IsNullOrWhiteSpace(dr.Source) && dr.HasPassLine);
                foreach (string n in new[] { "path_m", "critical_contacts" })
                {
                    MetricSpec m = peg.Metrics[n];
                    Check("peg: " + n + " empty, no pass line", m.Target == null && m.Max == null && m.Source == null && !m.HasPassLine);
                }
                Eq("peg: zero warnings", 0, peg.Warnings.Count);
                Eq("peg: StepCompleteEvent(1)", "step_complete:transfer_back", peg.StepCompleteEvent(1));
                Eq("peg: StepCompleteEvent(0)", "step_complete:transfer_out", peg.StepCompleteEvent(0));
                Eq("peg: IndexOfStep transfer_back", 1, peg.IndexOfStep("transfer_back"));
                Eq("peg: IndexOfStep absent", -1, peg.IndexOfStep("clip_duct"));
                Check("peg: Origin is the file path", peg.Origin != null && peg.Origin.EndsWith("fls_peg_transfer.json", StringComparison.Ordinal));
            }

            TaskDefinition chole = null;
            try { chole = TaskDefinition.LoadFile(Path.Combine(_tasksDir, "chole_cvs.json"), "chole_cvs"); Pass("task chole_cvs fixture loads"); }
            catch (Exception e) { Fail("task chole_cvs fixture loads", e.Message); }
            if (chole != null)
            {
                Eq("chole: steps", "retract_gallbladder,clear_triangle,expose_cystic_plate,critical_view,clip_duct,clip_artery,divide_duct,divide_artery",
                   string.Join(",", chole.Steps));
                Eq("chole: metric names", "time_s,critical_contacts,path_m", string.Join(",", chole.MetricNames));
                bool none = true;
                foreach (MetricSpec m in chole.Metrics.Values) if (m.HasPassLine || m.Source != null) none = false;
                Check("chole: all metrics empty, no pass line", none);
                Eq("chole: zero warnings", 0, chole.Warnings.Count);
                Eq("chole: IndexOfStep clip_artery", 5, chole.IndexOfStep("clip_artery"));
                Eq("chole: StepCompleteEvent(7)", "step_complete:divide_artery", chole.StepCompleteEvent(7));
            }

            Throws("task: missing file", () => TaskDefinition.LoadFile(Path.Combine(_tmp, "nope", "fls_peg_transfer.json"), "fls_peg_transfer"), "not found", "Tell C.");
            Throws("task: fixture with wrong expected id", () => TaskDefinition.LoadFile(Path.Combine(_tasksDir, "chole_cvs.json"), "fls_peg_transfer"), "does not match the file name");
        }

        // ---------- negative task files ----------

        static void TestTaskErrors()
        {
            Throws("task: malformed JSON", () => ParseTask("{\"schema_version\":1,"), "test.json", "line", "Tell C.");
            Throws("task: duplicate key", () => ParseTask(TaskJson(extra: "\"task_id\":\"fls_peg_transfer\"")), "duplicate key 'task_id'");
            Throws("task: trailing garbage", () => ParseTask(TaskJson() + " }"), "after the JSON value");
            Throws("task: root is an array", () => ParseTask("[]"), "root must be a JSON object");

            Throws("task: schema_version 2", () => ParseTask(TaskJson(schema: "2")), "schema_version is 2", "this build reads 1", "Tell C.");
            Throws("task: schema_version missing", () => ParseTask(TaskJson(schema: null)), "schema_version is missing", "this build reads 1");
            Throws("task: schema_version string \"1\"", () => ParseTask(TaskJson(schema: "\"1\"")), "schema_version is the string", "this build reads 1");

            Throws("task: task_id mismatch with expected", () => ParseTask(TaskJson(), "chole_cvs"), "does not match the file name 'chole_cvs'");
            Throws("task: task_id not in 2.3 list (fls_knot_tying)", () => ParseTask(TaskJson(taskId: "\"fls_knot_tying\""), "fls_knot_tying"), "fls_knot_tying", "AGENTS.md 2.3");
            Throws("task: task_id missing", () => ParseTask(TaskJson(taskId: null)), "task_id is missing");
            Throws("task: task_id uppercase", () => ParseTask(TaskJson(taskId: "\"FLS_peg_transfer\""), null), "FLS_peg_transfer");

            Throws("task: steps missing", () => ParseTask(TaskJson(steps: null)), "steps is missing");
            Throws("task: steps empty", () => ParseTask(TaskJson(steps: "[]")), "steps is empty");
            Throws("task: steps not array", () => ParseTask(TaskJson(steps: "\"transfer_out\"")), "steps is the string");
            Throws("task: step non-string", () => ParseTask(TaskJson(steps: "[\"transfer_out\",5]")), "steps[1]", "expected a string");
            Throws("task: duplicate step", () => ParseTask(TaskJson(steps: "[\"transfer_out\",\"transfer_out\"]")), "steps[1]", "duplicate");
            Throws("task: step uppercase", () => ParseTask(TaskJson(steps: "[\"Transfer_out\"]")), "steps[0]", "Transfer_out");
            Throws("task: step with space", () => ParseTask(TaskJson(steps: "[\"transfer out\"]")), "steps[0]", "transfer out");
            Throws("task: step with colon", () => ParseTask(TaskJson(steps: "[\"ok\",\"a:b\"]")), "steps[1]", "a:b");
            Throws("task: step empty string", () => ParseTask(TaskJson(steps: "[\"\"]")), "steps[0]");

            Throws("task: metrics missing", () => ParseTask(TaskJson(metrics: null)), "metrics is missing");
            Throws("task: metrics not object", () => ParseTask(TaskJson(metrics: "[]")), "metrics is an array");
            Throws("task: metric value not object", () => ParseTask(TaskJson(metrics: "{\"time_s\":48}")), "metric 'time_s'", "expected an object");
            Throws("task: metric name uppercase", () => ParseTask(TaskJson(metrics: "{\"Time_s\":{}}")), "Time_s");
            Throws("task: target non-number", () => ParseTask(TaskJson(metrics: "{\"time_s\":{\"target\":\"48\",\"source\":\"s\"}}")), "time_s", "target", "expected a number");
            Throws("task: negative max", () => ParseTask(TaskJson(metrics: "{\"drops\":{\"max\":-1,\"source\":\"s\"}}")), "drops", "max is -1", "0 or more");
            Throws("task: NaN-like string target", () => ParseTask(TaskJson(metrics: "{\"time_s\":{\"target\":\"NaN\",\"source\":\"s\"}}")), "target", "NaN");
            Throws("task: bare NaN token is malformed JSON", () => ParseTask(TaskJson(metrics: "{\"time_s\":{\"target\":NaN,\"source\":\"s\"}}")), "line");
            Throws("task: huge number out of range", () => ParseTask(TaskJson(metrics: "{\"time_s\":{\"target\":1e999,\"source\":\"s\"}}")), "out of range");
            Throws("task: source non-string", () => ParseTask(TaskJson(metrics: "{\"time_s\":{\"target\":1,\"source\":5}}")), "source");

            // Empty metrics object is allowed.
            try { var d = ParseTask(TaskJson(metrics: "{}")); Eq("task: empty metrics object allowed", 0, d.MetricNames.Count); }
            catch (Exception e) { Fail("task: empty metrics object allowed", e.Message); }
        }

        // ---------- warnings, not errors ----------

        static void TestTaskWarnings()
        {
            WarnCase("warn: target without source dropped",
                     "{\"time_s\":{\"target\":48}}", "time_s", m => m.Target == null && !m.HasPassLine, "'time_s' target has no source", "AGENTS.md 2.6");
            WarnCase("warn: max without source dropped (Contract 3 example critical_contacts)",
                     "{\"critical_contacts\":{\"max\":0}}", "critical_contacts", m => m.Max == null && !m.HasPassLine, "'critical_contacts' max has no source", "without a pass line");
            WarnCase("warn: whitespace source counts as none",
                     "{\"time_s\":{\"target\":48,\"max\":300,\"source\":\"   \"}}", "time_s", m => m.Target == null && m.Max == null && m.Source == null, "target has no source", null);
            WarnCase("warn: null source counts as none",
                     "{\"drops\":{\"max\":0,\"source\":null}}", "drops", m => m.Max == null, "max has no source", null);
            WarnCase("warn: unknown key inside a metric",
                     "{\"time_s\":{\"target\":48,\"source\":\"s\",\"unit\":\"s\"}}", "time_s", m => m.Target == 48, "unknown key 'unit'", null);

            try
            {
                var d = ParseTask(TaskJson(extra: "\"title\":\"Peg transfer\""));
                Check("warn: unknown top-level key is a warning", d.Warnings.Count == 1 && AnyContains(d.Warnings, "unknown top-level key 'title'"),
                      "warnings: " + string.Join(" | ", d.Warnings));
            }
            catch (Exception e) { Fail("warn: unknown top-level key is a warning", "threw: " + e.Message); }

            try
            {
                var d = ParseTask(TaskJson(metrics: "{\"time_s\":{\"target\":48,\"max\":300}}"));
                Eq("warn: target and max without source give two warnings", 2, d.Warnings.Count);
            }
            catch (Exception e) { Fail("warn: target and max without source give two warnings", "threw: " + e.Message); }
        }

        static void WarnCase(string name, string metrics, string metric, Func<MetricSpec, bool> ok, string frag1, string frag2)
        {
            try
            {
                var d = ParseTask(TaskJson(metrics: metrics));
                bool good = ok(d.Metrics[metric]) && AnyContains(d.Warnings, frag1) && (frag2 == null || AnyContains(d.Warnings, frag2))
                            && AnyContains(d.Warnings, "test.json");
                Check(name, good, "warnings: " + string.Join(" | ", d.Warnings));
            }
            catch (Exception e) { Fail(name, "threw: " + e.Message); }
        }

        // ---------- site profiles ----------

        static void TestProfiles()
        {
            string profiles = NewDir("profiles");
            string assets = NewDir("assets");
            Directory.CreateDirectory(Path.Combine(assets, "case_001"));
            File.WriteAllText(Path.Combine(assets, "case_001", "manifest.json"),
                "{\"schema_version\":1,\"case_id\":\"case_001\",\"source\":\"test\",\"modality\":\"CT\",\"structures\":[]}");
            string emptyTasks = NewDir("empty_tasks");

            string Write(string id, string body)
            {
                string p = Path.Combine(profiles, id + ".json");
                File.WriteAllText(p, body);
                return p;
            }
            string Prof(string id, string fields) { return "{\"schema_version\":1,\"profile_id\":\"" + id + "\"" + (fields.Length > 0 ? "," + fields : "") + "}"; }

            // valid
            try
            {
                var p = SiteProfile.LoadFile(Write("site_peg", Prof("site_peg", "\"site\":\"Test site\",\"case_id\":\"case_000\",\"task_id\":\"fls_peg_transfer\",\"mode\":\"practice\"")), _tasksDir, assets);
                Check("profile: valid peg (case_000)", p.ProfileId == "site_peg" && p.CaseId == "case_000" && p.TaskId == "fls_peg_transfer"
                      && p.Mode == "practice" && p.RoomId == null && p.Site == "Test site" && p.Task != null && p.Task.Steps.Count == 2 && p.Warnings.Count == 0,
                      "got case=" + p.CaseId + " task=" + p.TaskId + " room=" + Show(p.RoomId) + " warnings=" + p.Warnings.Count);
            }
            catch (Exception e) { Fail("profile: valid peg (case_000)", e.Message); }

            try
            {
                var p = SiteProfile.LoadFile(Write("site_anatomy", Prof("site_anatomy", "\"case_id\":\"case_001\",\"mode\":\"assessed\"")), _tasksDir, assets);
                Check("profile: valid anatomy (case_001)", p.CaseId == "case_001" && p.Mode == "assessed" && p.TaskId == null && p.Task == null && p.Site == null);
            }
            catch (Exception e) { Fail("profile: valid anatomy (case_001)", e.Message); }

            try
            {
                var p = SiteProfile.LoadFile(Write("site_chole", Prof("site_chole", "\"case_id\":\"case_001\",\"task_id\":\"chole_cvs\",\"room_id\":\"or_main\"")), _tasksDir, assets);
                Check("profile: valid chole with room_id", p.RoomId == "or_main" && p.Task != null && p.Task.Steps.Count == 8 && p.Mode == null);
            }
            catch (Exception e) { Fail("profile: valid chole with room_id", e.Message); }

            try
            {
                var p = SiteProfile.LoadFile(Write("site_room", Prof("site_room", "\"room_id\":\"or_main\"")), null, null);
                Check("profile: room only needs no tasks or assets folder", p.RoomId == "or_main" && p.CaseId == null);
            }
            catch (Exception e) { Fail("profile: room only needs no tasks or assets folder", e.Message); }

            try
            {
                var p = SiteProfile.Parse(Prof("anything", "\"mode\":\"practice\""), null, "label");
                Check("profile: Parse with null expected id skips name check", p.ProfileId == "anything" && p.Origin == "label");
            }
            catch (Exception e) { Fail("profile: Parse with null expected id skips name check", e.Message); }

            // errors
            Throws("profile: profile_id mismatch with file name",
                () => SiteProfile.LoadFile(Write("site_a", Prof("site_b", "\"mode\":\"practice\"")), _tasksDir, assets), "profile_id 'site_b'", "site_a");
            Throws("profile: unknown key (tools)",
                () => SiteProfile.LoadFile(Write("site_tools", Prof("site_tools", "\"mode\":\"practice\",\"tools\":[\"grasper_L\"]")), _tasksDir, assets), "unknown key 'tools'");
            Throws("profile: no optional fields",
                () => SiteProfile.LoadFile(Write("site_empty", Prof("site_empty", "\"site\":\"Only a name\"")), _tasksDir, assets), "case_id, task_id, room_id, mode");
            Throws("profile: bad mode",
                () => SiteProfile.LoadFile(Write("site_mode", Prof("site_mode", "\"mode\":\"exam\"")), _tasksDir, assets), "mode 'exam'");
            Throws("profile: case_id case_1",
                () => SiteProfile.LoadFile(Write("site_case1", Prof("site_case1", "\"case_id\":\"case_1\"")), _tasksDir, assets), "case_id 'case_1'");
            Throws("profile: chole with case_000",
                () => SiteProfile.LoadFile(Write("site_c0", Prof("site_c0", "\"case_id\":\"case_000\",\"task_id\":\"chole_cvs\"")), _tasksDir, assets), "chole_cvs", "case_000");
            Throws("profile: peg with case_001",
                () => SiteProfile.LoadFile(Write("site_p1", Prof("site_p1", "\"case_id\":\"case_001\",\"task_id\":\"fls_peg_transfer\"")), _tasksDir, assets), "box-trainer", "case_001");
            Throws("profile: task file missing",
                () => SiteProfile.LoadFile(Write("site_notask", Prof("site_notask", "\"task_id\":\"fls_pattern_cut\"")), _tasksDir, assets), "fls_pattern_cut", "not found");
            Throws("profile: task file missing (empty tasks dir)",
                () => SiteProfile.LoadFile(Write("site_notask2", Prof("site_notask2", "\"task_id\":\"fls_peg_transfer\"")), emptyTasks, assets), "not found");
            Throws("profile: tasks dir null",
                () => SiteProfile.LoadFile(Write("site_notasksdir", Prof("site_notasksdir", "\"task_id\":\"fls_peg_transfer\"")), null, assets), "tasks folder");
            Throws("profile: case manifest missing",
                () => SiteProfile.LoadFile(Write("site_c2", Prof("site_c2", "\"case_id\":\"case_002\"")), _tasksDir, assets), "case_002", "manifest", "Ask A.");
            Throws("profile: assets dir null with scan case",
                () => SiteProfile.LoadFile(Write("site_noassets", Prof("site_noassets", "\"case_id\":\"case_001\"")), _tasksDir, null), "Ask A.");
            Throws("profile: schema_version 2",
                () => SiteProfile.LoadFile(Write("site_v2", "{\"schema_version\":2,\"profile_id\":\"site_v2\",\"mode\":\"practice\"}"), _tasksDir, assets), "schema_version is 2");
            Throws("profile: schema_version missing",
                () => SiteProfile.LoadFile(Write("site_v0", "{\"profile_id\":\"site_v0\",\"mode\":\"practice\"}"), _tasksDir, assets), "schema_version");
            Throws("profile: room_id with uppercase",
                () => SiteProfile.LoadFile(Write("site_room_uc", Prof("site_room_uc", "\"room_id\":\"OR_main\"")), _tasksDir, assets), "room_id 'OR_main'");
            Throws("profile: task_id not in 2.3 list",
                () => SiteProfile.LoadFile(Write("site_knot", Prof("site_knot", "\"task_id\":\"fls_knot_tying\"")), _tasksDir, assets), "fls_knot_tying", "AGENTS.md 2.3");
            Throws("profile: malformed JSON",
                () => SiteProfile.LoadFile(Write("site_bad", "{\"schema_version\":1,"), _tasksDir, assets), "site_bad", "line");
            Throws("profile: duplicate key",
                () => SiteProfile.LoadFile(Write("site_dup", "{\"schema_version\":1,\"profile_id\":\"site_dup\",\"mode\":\"practice\",\"mode\":\"assessed\"}"), _tasksDir, assets), "duplicate key 'mode'");
            Throws("profile: missing file",
                () => SiteProfile.LoadFile(Path.Combine(profiles, "does_not_exist.json"), _tasksDir, assets), "not found");
            Throws("profile: bad task file surfaces task error",
                () =>
                {
                    string bad = NewDir("bad_tasks");
                    File.WriteAllText(Path.Combine(bad, "fls_peg_transfer.json"), TaskJson(schema: "2"));
                    SiteProfile.LoadFile(Write("site_badtask", Prof("site_badtask", "\"task_id\":\"fls_peg_transfer\"")), bad, assets);
                }, "schema_version is 2", "Tell C.");

            // task warnings propagate
            try
            {
                string warnTasks = NewDir("warn_tasks");
                File.WriteAllText(Path.Combine(warnTasks, "fls_peg_transfer.json"), TaskJson(metrics: "{\"critical_contacts\":{\"max\":0}}"));
                var p = SiteProfile.LoadFile(Write("site_warn", Prof("site_warn", "\"case_id\":\"case_000\",\"task_id\":\"fls_peg_transfer\"")), warnTasks, assets);
                Check("profile: task warnings propagate to profile Warnings",
                      p.Warnings.Count == 1 && AnyContains(p.Warnings, "max has no source") && p.Task.Warnings.Count == 1,
                      "warnings: " + string.Join(" | ", p.Warnings));
            }
            catch (Exception e) { Fail("profile: task warnings propagate to profile Warnings", e.Message); }
        }
    }
}
