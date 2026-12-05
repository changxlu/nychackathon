// Run in Play mode with: unity command script eval --file cs-tests/playmode/ConfigLoad.cs
// Checks SurgSim.Config inside the editor (Unity's Mono, Unity's file paths): C's two task files from the test
// fixtures, three bad task files, a valid and an invalid site profile, the three example profiles in
// unity/config/profiles, and that -profile is off by default. The full suite is ../config-tests.sh on .NET.
// Returns {"pass":bool,"checks":[{"name":..,"ok":..,"detail":..}]}. Temp folders: env SURGSIM_TEST_TMP or the
// system temp folder; deleted at the end.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SurgSim.Config;

static string Esc(string s)
{
    if (s == null) return "null";
    var b = new StringBuilder("\"");
    foreach (char c in s)
    {
        if (c == '"' || c == '\\') b.Append('\\').Append(c);
        else if (c < 0x20) b.Append("\\u").Append(((int)c).ToString("x4"));
        else b.Append(c);
    }
    return b.Append('"').ToString();
}

var checks = new List<(string name, bool ok, string detail)>();
void Add(string name, bool ok, string detail) { checks.Add((name, ok, detail ?? "")); }
void Expect(string name, Func<bool> test, string detail)
{
    try { Add(name, test(), detail); }
    catch (Exception e) { Add(name, false, e.GetType().Name + ": " + e.Message); }
}
void ExpectError(string name, Action a, string fragment)
{
    try { a(); Add(name, false, "no ConfigException; expected one containing '" + fragment + "'"); }
    catch (ConfigException e) { Add(name, e.Message.Contains(fragment), e.Message); }
    catch (Exception e) { Add(name, false, "wrong exception " + e.GetType().Name + ": " + e.Message); }
}

string unityDir = Path.GetDirectoryName(Application.dataPath);
string tasksDir = Path.Combine(unityDir, "cs-tests", "fixtures", "config", "tasks");
string tmpBase = Environment.GetEnvironmentVariable("SURGSIM_TEST_TMP");
if (string.IsNullOrEmpty(tmpBase)) tmpBase = Path.Combine(Path.GetTempPath(), "surgsim-config-tests");
string tmp = Path.Combine(tmpBase, "playmode_" + Guid.NewGuid().ToString("N").Substring(0, 8));

try
{
    Directory.CreateDirectory(tmp);

    // Positive: C's task files.
    Expect("task fls_peg_transfer fixture", () =>
    {
        var d = TaskDefinition.LoadFile(Path.Combine(tasksDir, "fls_peg_transfer.json"), "fls_peg_transfer");
        return string.Join(",", d.Steps) == "transfer_out,transfer_back"
               && d.Metrics["time_s"].Target == 48 && d.Metrics["time_s"].Max == 300
               && d.Metrics["drops"].Max == 0 && !d.Metrics["path_m"].HasPassLine
               && d.Warnings.Count == 0 && d.StepCompleteEvent(1) == "step_complete:transfer_back";
    }, tasksDir);
    Expect("task chole_cvs fixture", () =>
    {
        var d = TaskDefinition.LoadFile(Path.Combine(tasksDir, "chole_cvs.json"), "chole_cvs");
        return d.Steps.Count == 8 && d.Steps[0] == "retract_gallbladder" && d.Steps[7] == "divide_artery"
               && d.IndexOfStep("clip_duct") == 4 && d.Warnings.Count == 0 && !d.Metrics["time_s"].HasPassLine;
    }, tasksDir);

    // Negative task files.
    ExpectError("task schema_version 2 rejected",
        () => TaskDefinition.Parse("{\"schema_version\":2,\"task_id\":\"fls_peg_transfer\",\"steps\":[\"a\"],\"metrics\":{}}", "fls_peg_transfer", "t.json"),
        "schema_version is 2");
    ExpectError("task duplicate step rejected",
        () => TaskDefinition.Parse("{\"schema_version\":1,\"task_id\":\"fls_peg_transfer\",\"steps\":[\"a\",\"a\"],\"metrics\":{}}", "fls_peg_transfer", "t.json"),
        "duplicate");
    ExpectError("task unknown task_id rejected",
        () => TaskDefinition.Parse("{\"schema_version\":1,\"task_id\":\"fls_knot_tying\",\"steps\":[\"a\"],\"metrics\":{}}", "fls_knot_tying", "t.json"),
        "AGENTS.md 2.3");

    // Profiles with temp folders.
    string profiles = Path.Combine(tmp, "profiles");
    string assets = Path.Combine(tmp, "assets");
    Directory.CreateDirectory(profiles);
    Directory.CreateDirectory(Path.Combine(assets, "case_001"));
    File.WriteAllText(Path.Combine(assets, "case_001", "manifest.json"), "{\"schema_version\":1,\"case_id\":\"case_001\",\"structures\":[]}");
    string good = Path.Combine(profiles, "pm_chole.json");
    File.WriteAllText(good, "{\"schema_version\":1,\"profile_id\":\"pm_chole\",\"case_id\":\"case_001\",\"task_id\":\"chole_cvs\",\"room_id\":\"or_main\",\"mode\":\"practice\"}");
    Expect("profile valid chole", () =>
    {
        var p = SiteProfile.LoadFile(good, tasksDir, assets);
        return p.RoomId == "or_main" && p.Task != null && p.Task.Steps.Count == 8;
    }, good);
    string bad = Path.Combine(profiles, "pm_bad.json");
    File.WriteAllText(bad, "{\"schema_version\":1,\"profile_id\":\"pm_bad\",\"case_id\":\"case_001\",\"task_id\":\"fls_peg_transfer\"}");
    ExpectError("profile peg with case_001 rejected", () => SiteProfile.LoadFile(bad, tasksDir, assets), "box-trainer");

    // Example profiles shipped in unity/config/profiles.
    string pd = ConfigPaths.ProfilesDir;
    Add("ConfigPaths.ProfilesDir ends with config/profiles",
        pd != null && pd.Replace('\\', '/').TrimEnd('/').EndsWith("config/profiles"), pd);
    foreach (string id in new[] { "example_peg", "example_anatomy", "example_chole" })
    {
        string path = Path.Combine(pd ?? "", id + ".json");
        Expect("example profile " + id + " parses", () => SiteProfile.Parse(File.ReadAllText(path), id, path).ProfileId == id, path);
    }

    // Off by default.
    if (!SiteProfile.Requested)
        Add("no -profile: Requested false, Current null, Error null",
            SiteProfile.Current == null && SiteProfile.Error == null, "current=" + (SiteProfile.Current == null ? "null" : "set") + " error=" + (SiteProfile.Error ?? "null"));
    else
        Add("no -profile check skipped (editor started with -profile)", true, "Current=" + (SiteProfile.Current != null ? SiteProfile.Current.ProfileId : "null") + " Error=" + (SiteProfile.Error ?? "null"));
}
catch (Exception e)
{
    Add("harness", false, e.GetType().Name + ": " + e.Message);
}
finally
{
    try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch (Exception e) { Add("cleanup", false, e.Message); }
}

bool pass = checks.Count > 0;
foreach (var c in checks) if (!c.ok) pass = false;
var sb = new StringBuilder("{\"pass\":" + (pass ? "true" : "false") + ",\"checks\":[");
for (int i = 0; i < checks.Count; i++)
    sb.Append(i > 0 ? "," : "").Append("{\"name\":" + Esc(checks[i].name) + ",\"ok\":" + (checks[i].ok ? "true" : "false") + ",\"detail\":" + Esc(checks[i].detail) + "}");
sb.Append("]}");
return sb.ToString();
