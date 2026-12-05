using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using SurgSim;

// Play mode check of session replay (owner B). Run it with the peg board on screen and no task running:
//   unity command script eval --timeout 120 --project-path <repo>/unity -- --file <repo>/unity/cs-tests/playmode/PlaybackCheck.cs --timeout 100
// Takes about 10 s. The returned log ends with "PLAYBACK CHECK PASS" or "PLAYBACK CHECK FAIL" (failed checks listed above it).
//
// Part 1 replays unity/tools/samples/s_20261205_052700.jsonl through SessionPlayback and asserts:
//   - the ghost poses equal the recorded values at sampled times (the file is parsed again here, independently
//     of SessionRecording), halfway between samples, before the first and after the last sample, seeking backwards;
//   - the clock follows real time at 1x, 2x and 0.5x, holds when paused, stops at the end, wraps with Loop;
//   - the label says "REPLAY of s_20261205_052700" and that it is not a live attempt;
//   - while replaying: input, the live tasks and the anatomy view disabled, live tools hidden and none registered with
//     TelemetryHub, no task running, no file created or changed in the sessions folders;
//   - after Stop: the scene is given back exactly (tools visible and registered in the same order, components
//     enabled, camera, peg objects, time scale), in the start layout.
// Part 2 replays a short generated chole_cvs session (written to the temp folder, never to sessions/) in which
// the right hand swaps grasper_R, hook, clip_applier and scissors, and asserts one right-hand tool is shown at a time.
//
// Not covered: the F9 / P / O / [ ] / J / L keys and the HUD slider (legacy Input cannot be driven from a script),
// what OnGUI draws when there is no Game view (batch mode), refusing a bad file (it logs a console error on
// purpose), and stopping when a live task starts (that would create a session file).

static bool Check(StringBuilder log, List<string> fails, int[] count, string name, bool ok, string detail = null)
{
    count[0]++;
    if (ok) { log.AppendLine("ok   " + name); return true; }
    string line = name + (string.IsNullOrEmpty(detail) ? "" : " [" + detail + "]");
    log.AppendLine("FAIL " + line);
    fails.Add(line);
    return false;
}

static async Task<bool> WaitFrames(int frames)
{
    int f0 = Time.frameCount;
    System.DateTime t0 = System.DateTime.UtcNow;
    while (Time.frameCount < f0 + frames)
    {
        if ((System.DateTime.UtcNow - t0).TotalSeconds > 10.0) return false; // Play mode is not advancing
        await Task.Yield();
    }
    return true;
}

static async Task Hold(float seconds)
{
    float t0 = Time.unscaledTime;
    System.DateTime w0 = System.DateTime.UtcNow;
    while (Time.unscaledTime - t0 < seconds && (System.DateTime.UtcNow - w0).TotalSeconds < seconds + 10.0) await Task.Yield();
}

// ---- reading the .jsonl again, without SessionRecording --------------------------------------------------

static double Num(string line, string key)
{
    int k = line.IndexOf("\"" + key + "\":", System.StringComparison.Ordinal);
    if (k < 0) return double.NaN;
    int s = k + key.Length + 3, e = s;
    while (e < line.Length && "0123456789+-.eE".IndexOf(line[e]) >= 0) e++;
    double v;
    return double.TryParse(line.Substring(s, e - s), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN;
}

static double[] Arr(string line, string key)
{
    int k = line.IndexOf("\"" + key + "\":[", System.StringComparison.Ordinal);
    if (k < 0) return null;
    int s = k + key.Length + 4, e = line.IndexOf(']', s);
    string[] parts = line.Substring(s, e - s).Split(',');
    var values = new double[parts.Length];
    for (int i = 0; i < parts.Length; i++) values[i] = double.Parse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture);
    return values;
}

static string Str(string line, string key)
{
    int k = line.IndexOf("\"" + key + "\":\"", System.StringComparison.Ordinal);
    if (k < 0) return null;
    int s = k + key.Length + 4, e = line.IndexOf('"', s);
    return line.Substring(s, e - s);
}

/// One tool's pose lines as written in the file.
static void ReadPoses(string[] lines, List<string> tools, Dictionary<string, List<double>> T, Dictionary<string, List<Vector3>> P,
    Dictionary<string, List<Quaternion>> Q, Dictionary<string, List<float>> J, out int poseLines, out int eventLines, out double maxT)
{
    poseLines = 0; eventLines = 0; maxT = 0.0;
    foreach (string line in lines)
    {
        double t = Num(line, "t");
        if (double.IsNaN(t)) continue; // header
        if (t > maxT) maxT = t;
        if (line.IndexOf("\"event\":", System.StringComparison.Ordinal) >= 0) { eventLines++; continue; }
        double[] pos = Arr(line, "pos"), rot = Arr(line, "rot");
        string tool = Str(line, "tool");
        if (pos == null || rot == null || tool == null) continue;
        poseLines++;
        if (!T.ContainsKey(tool))
        {
            tools.Add(tool);
            T[tool] = new List<double>(); P[tool] = new List<Vector3>(); Q[tool] = new List<Quaternion>(); J[tool] = new List<float>();
        }
        double len = System.Math.Sqrt(rot[0] * rot[0] + rot[1] * rot[1] + rot[2] * rot[2] + rot[3] * rot[3]);
        T[tool].Add(t);
        P[tool].Add(new Vector3((float)pos[0], (float)pos[1], (float)pos[2]));
        Q[tool].Add(new Quaternion((float)(rot[0] / len), (float)(rot[1] / len), (float)(rot[2] / len), (float)(rot[3] / len)));
        J[tool].Add((float)Num(line, "jaw"));
    }
}

// ---- comparing -------------------------------------------------------------------------------------------

// Largest component difference between two rotations, whichever sign each quaternion has.
static float QuatDiff(Quaternion a, Quaternion b)
{
    float same = Mathf.Max(Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y)), Mathf.Max(Mathf.Abs(a.z - b.z), Mathf.Abs(a.w - b.w)));
    float flipped = Mathf.Max(Mathf.Max(Mathf.Abs(a.x + b.x), Mathf.Abs(a.y + b.y)), Mathf.Max(Mathf.Abs(a.z + b.z), Mathf.Abs(a.w + b.w)));
    return Mathf.Min(same, flipped);
}

static PlaybackGhost Ghost(SessionPlayback pb, string tool)
{
    for (int i = 0; i < pb.Ghosts.Count; i++) if (pb.Ghosts[i].ToolId == tool) return pb.Ghosts[i];
    return null;
}

static string V(Vector3 v) { return v.x.ToString("R", CultureInfo.InvariantCulture) + "," + v.y.ToString("R", CultureInfo.InvariantCulture) + "," + v.z.ToString("R", CultureInfo.InvariantCulture); }
static string D(double d) { return d.ToString("0.######", CultureInfo.InvariantCulture); }

// ---- the live scene --------------------------------------------------------------------------------------

// TelemetryHub has no public view of its registered tools; the check reads its private list.
static List<ITelemetryTool> Registered(TelemetryHub hub)
{
    FieldInfo field = typeof(TelemetryHub).GetField("_tools", BindingFlags.Instance | BindingFlags.NonPublic);
    var tools = field != null ? field.GetValue(hub) as IEnumerable<ITelemetryTool> : null;
    return tools != null ? new List<ITelemetryTool>(tools) : null;
}

static string Names(List<ITelemetryTool> tools)
{
    if (tools == null) return "(TelemetryHub._tools not readable)";
    var sb = new StringBuilder();
    for (int i = 0; i < tools.Count; i++) sb.Append(i > 0 ? "," : "").Append(tools[i] != null ? tools[i].ToolId : "null");
    return sb.Length > 0 ? sb.ToString() : "(none)";
}

static string DirState(string dir)
{
    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return dir + ": (no folder)\n";
    string[] files = Directory.GetFiles(dir);
    System.Array.Sort(files, System.StringComparer.Ordinal);
    var sb = new StringBuilder(dir + ": " + files.Length.ToString(CultureInfo.InvariantCulture) + " file(s)\n");
    foreach (string f in files)
    {
        var info = new FileInfo(f);
        sb.Append("  ").Append(Path.GetFileName(f)).Append(' ').Append(info.Length.ToString(CultureInfo.InvariantCulture))
          .Append(" bytes ").Append(info.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)).Append('\n');
    }
    return sb.ToString();
}

static string SessionFolders()
{
    return DirState(RepoPaths.SessionsDir) + DirState(Path.Combine(Application.persistentDataPath, "sessions"));
}

// Everything a replay switches off or could disturb and must give back unchanged, one line per item.
static string SceneState(TelemetryHub hub)
{
    var sb = new StringBuilder();
    var tools = new List<string>();
    foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
    {
        var tool = mb as ITelemetryTool;
        if (tool != null) tools.Add("tool " + tool.ToolId + " (" + mb.GetType().Name + ") visible=" + mb.gameObject.activeSelf);
    }
    tools.Sort(System.StringComparer.Ordinal);
    foreach (string line in tools) sb.AppendLine(line);
    sb.AppendLine("registered with TelemetryHub, in order: " + Names(Registered(hub)));

    foreach (System.Type type in SessionPlayback.LiveBehaviours)
        foreach (UnityEngine.Object o in UnityEngine.Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var b = o as Behaviour;
            if (b != null) sb.AppendLine(type.Name + " enabled=" + b.enabled);
        }

    Camera cam = Camera.main;
    if (cam != null)
        sb.AppendLine("camera pos=" + V(cam.transform.position) + " euler=" + V(cam.transform.eulerAngles) +
                      " fov=" + cam.fieldOfView.ToString("R", CultureInfo.InvariantCulture) + " enabled=" + cam.enabled);
    else sb.AppendLine("camera none");

    PegTransferSceneBuilder board = UnityEngine.Object.FindAnyObjectByType<PegTransferSceneBuilder>(FindObjectsInactive.Include);
    if (board != null)
    {
        sb.AppendLine("peg board visible=" + board.gameObject.activeSelf);
        for (int i = 0; i < board.Objects.Count; i++)
            sb.AppendLine("peg object " + i + " visible=" + (board.Objects[i] != null && board.Objects[i].gameObject.activeSelf));
    }
    sb.AppendLine("timeScale=" + Time.timeScale.ToString("R", CultureInfo.InvariantCulture));
    sb.AppendLine("hub taskRunning=" + hub.TaskRunning + " session=" + hub.SessionId + " file=" + hub.SessionPath + " header=" + hub.HeaderLine);
    return sb.ToString();
}

// What must hold on every frame of a replay (AGENTS.md 2.6): nothing live can act or be recorded.
static void CheckLiveSceneOff(StringBuilder log, List<string> fails, int[] count, string when, TelemetryHub hub, string foldersBefore)
{
    bool anyEnabled = false;
    foreach (System.Type type in SessionPlayback.LiveBehaviours)
        foreach (UnityEngine.Object o in UnityEngine.Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var b = o as Behaviour;
            if (b != null && b.enabled) { anyEnabled = true; log.AppendLine("     still enabled: " + type.Name); }
        }
    Check(log, fails, count, when + ": every component in SessionPlayback.LiveBehaviours (input, live tasks, anatomy view) is disabled", !anyEnabled);

    string visible = "";
    foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
    {
        var tool = mb as ITelemetryTool;
        if (tool != null && mb.gameObject.activeInHierarchy) visible += tool.ToolId + " ";
    }
    Check(log, fails, count, when + ": no live tool is visible", visible.Length == 0, visible);

    List<ITelemetryTool> registered = Registered(hub);
    Check(log, fails, count, when + ": no live tool is registered with TelemetryHub", registered != null && registered.Count == 0, Names(registered));
    Check(log, fails, count, when + ": TelemetryHub is not running a task", !hub.TaskRunning);
    Check(log, fails, count, when + ": no file created or changed in the sessions folders", SessionFolders() == foldersBefore);
}

static void CheckPose(StringBuilder log, List<string> fails, int[] count, string name, PlaybackGhost ghost, Vector3 pos, Quaternion rot, float jaw)
{
    float dp = (ghost.Root.transform.position - pos).magnitude;
    float dq = QuatDiff(ghost.Root.transform.rotation, rot);
    float dj = Mathf.Abs(ghost.Jaw - jaw);
    Check(log, fails, count, name, ghost.Present && ghost.Root.activeSelf && dp <= 1e-6f && dq <= 2e-5f && dj <= 1e-5f,
        "present=" + ghost.Present + " pos off by " + D(dp) + " m, rot off by " + D(dq) + ", jaw off by " + D(dj));
}

// ---- part 1: the recorded peg transfer --------------------------------------------------------------------

static async Task PartOne(StringBuilder log, List<string> fails, int[] count, TelemetryHub hub, SessionPlayback pb, PlaybackHud hud)
{
    const string sessionId = "s_20261205_052700";
    string sample = Path.Combine(Path.Combine(Path.Combine(Path.Combine(RepoPaths.RepoRoot ?? "", "unity"), "tools"), "samples"), sessionId + ".jsonl");
    log.AppendLine("== part 1: " + sample);
    if (!Check(log, fails, count, "sample session file exists", File.Exists(sample), sample)) return;

    var tools = new List<string>();
    var T = new Dictionary<string, List<double>>();
    var P = new Dictionary<string, List<Vector3>>();
    var Q = new Dictionary<string, List<Quaternion>>();
    var J = new Dictionary<string, List<float>>();
    int poseLines, eventLines;
    double maxT;
    string[] lines = File.ReadAllLines(sample);
    ReadPoses(lines, tools, T, P, Q, J, out poseLines, out eventLines, out maxT);
    int moving = 0;
    foreach (string tool in tools) for (int k = 1; k < P[tool].Count; k++) if ((P[tool][k] - P[tool][k - 1]).magnitude > 5e-5f) moving++;
    log.AppendLine("file: " + lines.Length + " lines, " + poseLines + " pose lines for " + string.Join(",", tools.ToArray()) + ", " + eventLines +
                   " events, last t " + D(maxT) + ", " + moving + " samples where the tip moved");
    Check(log, fails, count, "the sample has two tools and plenty of motion to compare", tools.Count == 2 && moving > 200);

    string sceneBefore = SceneState(hub);
    string foldersBefore = SessionFolders();
    log.AppendLine("scene before:\n" + sceneBefore.TrimEnd());

    bool started = pb.Play(sample);
    if (!Check(log, fails, count, "Play(sample) starts a replay", started && pb.IsReplaying && pb.Recording != null, pb.LastError)) return;
    SessionRecording rec = pb.Recording;

    // ---- what is being replayed, and the label ----
    Check(log, fails, count, "recording is session " + sessionId + " (header of the file: " + Str(lines[0], "session_id") + ")",
        rec.SessionId == sessionId && Str(lines[0], "session_id") == sessionId, rec.SessionId);
    Check(log, fails, count, "recording has every pose line and event of the file, no error, no warning",
        rec.PoseCount == poseLines && rec.Events.Count == eventLines && rec.ErrorCount == 0 && rec.WarningCount == 0 && rec.Duration == maxT,
        "poses " + rec.PoseCount + "/" + poseLines + " events " + rec.Events.Count + "/" + eventLines + " errors " + rec.ErrorCount + " warnings " + rec.WarningCount + " duration " + D(rec.Duration));
    string banner = PlaybackHud.BannerFor(rec), description = PlaybackHud.DescriptionFor(rec);
    log.AppendLine("label: \"" + banner + "\" / \"" + description + "\"");
    Check(log, fails, count, "label says REPLAY of " + sessionId, banner == "REPLAY of " + sessionId, banner);
    Check(log, fails, count, "label names the recorded mode and task and says it is not a live attempt",
        description.Contains("practice") && description.Contains("fls_peg_transfer") && description.Contains("not a live attempt") && description.Contains("nothing is recorded"), description);
    Check(log, fails, count, "the HUD component is on the playback object and enabled", hud.isActiveAndEnabled && hud.gameObject == pb.gameObject);
    Check(log, fails, count, "peg recording: board shown, peg objects hidden, no scene note", !pb.BoardHidden && pb.ObjectsHidden && pb.SceneNote == null, pb.SceneNote);

    await WaitFrames(2); // primitives lose their colliders at the end of the frame they were made in
    Check(log, fails, count, "one ghost per recorded tool", pb.Ghosts.Count == tools.Count, pb.Ghosts.Count.ToString());
    int physics = 0, telemetry = 0;
    for (int i = 0; i < pb.Ghosts.Count; i++)
    {
        GameObject root = pb.Ghosts[i].Root;
        physics += root.GetComponentsInChildren<Collider>(true).Length + root.GetComponentsInChildren<Rigidbody>(true).Length;
        foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true)) if (mb is ITelemetryTool) telemetry++;
    }
    Check(log, fails, count, "ghosts have no collider, no Rigidbody and are not telemetry tools", physics == 0 && telemetry == 0, physics + " physics, " + telemetry + " tools");
    CheckLiveSceneOff(log, fails, count, "at start", hub, foldersBefore);

    // ---- stepping through, paused ----
    pb.SetPaused(true);
    int compared = 0, bad = 0;
    float worstPos = 0f, worstRot = 0f, worstJaw = 0f;
    string firstBad = null;
    bool clockHeld = true;
    for (int ti = 0; ti < tools.Count; ti++)
    {
        string tool = tools[ti];
        PlaybackGhost ghost = Ghost(pb, tool);
        if (!Check(log, fails, count, "ghost for " + tool, ghost != null)) continue;
        int n = T[tool].Count;
        const int steps = 120;
        for (int s = 0; s <= steps; s++)
        {
            // First tool forwards through the recording, second tool backwards (every seek goes back in time).
            int step = ti % 2 == 0 ? s : steps - s;
            int k = (int)((long)step * (n - 1) / steps);
            double t = T[tool][k];
            pb.Seek(t, true);
            if (s % 20 == 0)
            {
                await WaitFrames(1); // Update runs: paused, so neither the clock nor the pose may move
                if (pb.Clock != t) clockHeld = false;
            }
            float dp = (ghost.Root.transform.position - P[tool][k]).magnitude;
            float dq = QuatDiff(ghost.Root.transform.rotation, Q[tool][k]);
            float dj = Mathf.Abs(ghost.Jaw - J[tool][k]);
            worstPos = Mathf.Max(worstPos, dp); worstRot = Mathf.Max(worstRot, dq); worstJaw = Mathf.Max(worstJaw, dj);
            compared++;
            if (!(ghost.Present && ghost.Root.activeSelf && pb.Clock == t && dp <= 1e-6f && dq <= 2e-5f && dj <= 1e-5f))
            {
                bad++;
                if (firstBad == null) firstBad = tool + " at t=" + D(t) + " (sample " + k + "): pos off " + D(dp) + " m, rot off " + D(dq) + ", jaw off " + D(dj) + ", clock " + D(pb.Clock);
            }
        }
    }
    Check(log, fails, count, "ghost pose equals the recorded pos, rot and jaw at " + compared + " sampled times (forwards and backwards)", bad == 0 && compared > 0,
        bad + " differ; first: " + firstBad);
    log.AppendLine("     largest difference: pos " + D(worstPos) + " m, rot component " + D(worstRot) + ", jaw " + D(worstJaw));
    Check(log, fails, count, "paused: frames pass and the clock stays where it was put", clockHeld);

    // Halfway between two samples: the blend of the two, on the short arc.
    {
        string tool = tools[0];
        PlaybackGhost ghost = Ghost(pb, tool);
        int n = T[tool].Count, midBad = 0, midDone = 0;
        string firstMid = null;
        for (int s = 1; s <= 40 && ghost != null; s++)
        {
            int k = (int)((long)s * (n - 2) / 41);
            if (T[tool][k + 1] <= T[tool][k]) continue;
            pb.Seek(0.5 * (T[tool][k] + T[tool][k + 1]), true);
            Quaternion qb = Q[tool][k + 1];
            if (Quaternion.Dot(Q[tool][k], qb) < 0f) qb = new Quaternion(-qb.x, -qb.y, -qb.z, -qb.w);
            Vector3 pos = Vector3.LerpUnclamped(P[tool][k], P[tool][k + 1], 0.5f);
            Quaternion rot = Quaternion.Slerp(Q[tool][k], qb, 0.5f);
            float jaw = 0.5f * (J[tool][k] + J[tool][k + 1]);
            float dp = (ghost.Root.transform.position - pos).magnitude, dq = QuatDiff(ghost.Root.transform.rotation, rot), dj = Mathf.Abs(ghost.Jaw - jaw);
            midDone++;
            if (!(dp <= 2e-6f && dq <= 5e-5f && dj <= 1e-4f))
            {
                midBad++;
                if (firstMid == null) firstMid = "between samples " + k + " and " + (k + 1) + ": pos off " + D(dp) + " m, rot off " + D(dq) + ", jaw off " + D(dj);
            }
        }
        Check(log, fails, count, "halfway between two samples the pose is the blend of the two (" + midDone + " places)", midBad == 0 && midDone > 20, midBad + " differ; first: " + firstMid);

        // Jaw hinges follow the recorded jaw (28 degrees fully open, as on the live grasper).
        int open = J[tool].FindIndex(j => j > 0.99f), closed = J[tool].FindIndex(j => j < 0.01f);
        Transform hinge = ghost != null ? ghost.Root.transform.Find("JawUpper") : null;
        if (Check(log, fails, count, "the recording has an open and a closed jaw sample, and the ghost has jaw hinges", open >= 0 && closed >= 0 && hinge != null))
        {
            pb.Seek(T[tool][open], true);
            float openAngle = Quaternion.Angle(hinge.localRotation, Quaternion.identity);
            pb.Seek(T[tool][closed], true);
            float closedAngle = Quaternion.Angle(hinge.localRotation, Quaternion.identity);
            Check(log, fails, count, "jaw blades are open where jaw = 1 and shut where jaw = 0", Mathf.Abs(openAngle - 28f) < 0.5f && closedAngle < 0.5f, "open " + D(openAngle) + " deg, closed " + D(closedAngle) + " deg");
        }
    }

    // The ends: clamped, never extrapolated. task_end is after the last pose line in this file.
    pb.Seek(-5.0, true);
    Check(log, fails, count, "seeking before the start gives t = 0", pb.Clock == 0.0, D(pb.Clock));
    foreach (string tool in tools) CheckPose(log, fails, count, tool + " at t = 0 is its first recorded pose", Ghost(pb, tool), P[tool][0], Q[tool][0], J[tool][0]);
    pb.Seek(maxT + 5.0, true);
    Check(log, fails, count, "seeking past the end gives t = duration and does not end the replay by itself", pb.Clock == maxT && pb.IsReplaying, D(pb.Clock));
    foreach (string tool in tools)
    {
        int last = T[tool].Count - 1;
        CheckPose(log, fails, count, tool + " at the end is its last recorded pose (held from t=" + D(T[tool][last]) + ")", Ghost(pb, tool), P[tool][last], Q[tool][last], J[tool][last]);
    }
    pb.Seek(30.0, true);
    pb.Seek(3.0, true);
    Check(log, fails, count, "seeking backwards from 30 s to 3 s", pb.Clock == 3.0 && !pb.Ended, D(pb.Clock));
    Check(log, fails, count, "event ticker source follows the clock backwards (EventsUpTo)", rec.EventsUpTo(pb.Clock) == rec.EventsUpTo(3.0) && rec.EventsUpTo(30.0) > rec.EventsUpTo(3.0));

    // ---- running in real time ----
    float[] speeds = { 1f, 2f, 0.5f };
    foreach (float speed in speeds)
    {
        pb.Seek(5.0, true);
        float got = pb.SetSpeed(speed);
        pb.SetPaused(false);
        await WaitFrames(2);
        double c0 = pb.Clock; float u0 = Time.unscaledTime;
        await Hold(0.6f);
        double c1 = pb.Clock; float u1 = Time.unscaledTime;
        double expected = (u1 - u0) * speed, measured = c1 - c0;
        Check(log, fails, count, "at " + D(speed) + "x the clock advances " + D(speed) + " s per second",
            got == speed && pb.Speed == speed && expected > 0.0 && System.Math.Abs(measured / expected - 1.0) < 0.25,
            "advanced " + D(measured) + " s in " + D(u1 - u0) + " s of real time");
    }
    pb.SetSpeed(1f);
    pb.SetPaused(true);
    double held = pb.Clock;
    await Hold(0.25f);
    Check(log, fails, count, "pause holds the clock", pb.Paused && pb.Clock == held, D(held) + " -> " + D(pb.Clock));

    bool loopBefore = pb.Loop;
    pb.Loop = false;
    pb.Seek(maxT - 0.15, false);
    Check(log, fails, count, "Seek(t) resumes from pause", !pb.Paused);
    System.DateTime w0 = System.DateTime.UtcNow;
    while (!pb.Ended && (System.DateTime.UtcNow - w0).TotalSeconds < 5.0) await Task.Yield();
    Check(log, fails, count, "without loop the replay stops at the end and stays a replay", pb.Ended && pb.Clock == maxT && pb.IsReplaying, "ended=" + pb.Ended + " clock=" + D(pb.Clock));
    pb.Loop = true;
    pb.Seek(maxT - 0.15, false);
    w0 = System.DateTime.UtcNow;
    while (pb.Clock > 1.0 && (System.DateTime.UtcNow - w0).TotalSeconds < 5.0) await Task.Yield();
    Check(log, fails, count, "with loop the clock wraps to the start and keeps playing", pb.Clock < 1.0 && !pb.Ended && !pb.Paused && pb.IsReplaying, "clock=" + D(pb.Clock) + " ended=" + pb.Ended);
    pb.Loop = loopBefore;
    pb.SetPaused(true);

    // ---- the label as drawn, if this editor draws IMGUI at all ----
    if (hud.DrawnFrame >= 0)
        Check(log, fails, count, "OnGUI drew the banner \"" + banner + "\" (frame " + hud.DrawnFrame + ")", hud.DrawnBanner == banner, hud.DrawnBanner);
    else
        log.AppendLine("note OnGUI has not repainted (no Game view, as in batch mode): the banner text was checked, its drawing was not");

    CheckLiveSceneOff(log, fails, count, "after " + Time.frameCount + " frames of replay", hub, foldersBefore);

    // ---- stop: the scene comes back ----
    pb.Stop(null);
    CheckToolsAtStart(log, fails, count);
    await WaitFrames(3);
    string sceneAfter = SceneState(hub);
    Check(log, fails, count, "Stop ends the replay and removes the ghosts", !pb.IsReplaying && pb.Recording == null && pb.Ghosts.Count == 0 && GameObject.Find("ReplayGhosts") == null && !pb.ObjectsHidden && !pb.BoardHidden);
    if (!Check(log, fails, count, "scene given back exactly (tools visible and registered in the same order, components enabled, camera, peg objects, time scale, hub)", sceneAfter == sceneBefore))
        log.AppendLine("scene after:\n" + sceneAfter.TrimEnd());
    CheckObjectsAtStart(log, fails, count);
    Check(log, fails, count, "still no file created or changed in the sessions folders", SessionFolders() == foldersBefore);
}

// After a replay the peg task is in its start layout, as after the R key. The tools are looked at in the
// frame of the Stop call, before live input (the mouse, if it is over the Game view) can move them again.
static void CheckToolsAtStart(StringBuilder log, List<string> fails, int[] count)
{
    PegTransferTask task = UnityEngine.Object.FindAnyObjectByType<PegTransferTask>();
    string off = "";
    foreach (Grasper g in UnityEngine.Object.FindObjectsByType<Grasper>(FindObjectsSortMode.None))
        if (g.Closed || g.Held != null || (g.TargetPosition - g.Home).magnitude > 1e-6f) off += g.ToolId + " ";
    Check(log, fails, count, "right after Stop: peg task enabled and Idle, visible graspers open at their home position",
        task != null && task.enabled && task.Current == PegTransferTask.Phase.Idle && off.Length == 0,
        "phase=" + (task != null ? task.Current.ToString() : "no task") + " not at home or not open: " + off);
}

static void CheckObjectsAtStart(StringBuilder log, List<string> fails, int[] count)
{
    PegTransferTask task = UnityEngine.Object.FindAnyObjectByType<PegTransferTask>();
    PegTransferSceneBuilder board = UnityEngine.Object.FindAnyObjectByType<PegTransferSceneBuilder>();
    Check(log, fails, count, "three frames later: no task started, all objects on the left pegs",
        task != null && task.Current == PegTransferTask.Phase.Idle && board != null && board.CountOn(true) == board.Objects.Count,
        "phase=" + (task != null ? task.Current.ToString() : "no task") + " onLeft=" + (board != null ? board.CountOn(true).ToString() : "no board"));
}

// ---- part 2: instruments other than graspers, swapped during the session ----------------------------------

static string PoseLine(double t, string tool, double x, double jaw, string contact)
{
    return "{\"t\":" + t.ToString("0.###", CultureInfo.InvariantCulture) + ",\"tool\":\"" + tool + "\",\"pos\":[" + x.ToString("0.####", CultureInfo.InvariantCulture) +
           ",0.03,0.01],\"rot\":[0,0.3827,0,0.9239],\"jaw\":" + jaw.ToString("0.####", CultureInfo.InvariantCulture) +
           ",\"contact\":" + (contact == null ? "null" : "\"" + contact + "\"") + ",\"force\":null}";
}

static string RightTool(double t) { return t < 1.0 ? "grasper_R" : t < 2.0 ? "hook" : t < 2.5 ? "clip_applier" : t < 3.0 ? "scissors" : "grasper_R"; }

static async Task PartTwo(StringBuilder log, List<string> fails, int[] count, TelemetryHub hub, SessionPlayback pb)
{
    const string sessionId = "s_playbackcheck_swap";
    string path = Path.Combine(Application.temporaryCachePath, sessionId + ".jsonl");
    log.AppendLine("== part 2: generated chole_cvs session with instrument swaps, " + path);

    var sb = new StringBuilder();
    sb.Append("{\"schema_version\":1,\"session_id\":\"" + sessionId + "\",\"user_id\":\"u_01\",\"task_id\":\"chole_cvs\",\"case_id\":\"case_001\",\"mode\":\"assessed\"}\n");
    sb.Append("{\"t\":0,\"event\":\"task_start\"}\n");
    for (int k = 0; k <= 120; k++)
    {
        double t = System.Math.Round(k / 30.0, 3, System.MidpointRounding.AwayFromZero);
        string right = RightTool(t);
        sb.Append(PoseLine(t, "grasper_L", -0.02, 0, "gallbladder")).Append('\n');
        sb.Append(PoseLine(t, right, 0.02 + 0.01 * t, right == "hook" ? 0 : 1, right == "hook" ? "cystic_duct" : null)).Append('\n');
        if (k == 45) sb.Append("{\"t\":1.5,\"event\":\"critical_contact:cystic_duct\",\"tool\":\"hook\"}\n");
        if (k == 68) sb.Append("{\"t\":2.267,\"event\":\"clip_placed:cystic_duct\",\"tool\":\"clip_applier\"}\n");
        if (k == 83) sb.Append("{\"t\":2.767,\"event\":\"cut:cystic_duct\",\"tool\":\"scissors\"}\n");
    }
    sb.Append("{\"t\":4.02,\"event\":\"task_end\"}\n");

    string sceneBefore = SceneState(hub);
    string foldersBefore = SessionFolders();
    try
    {
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        bool started = pb.Play(path);
        if (!Check(log, fails, count, "Play(generated session) starts a replay", started && pb.IsReplaying, pb.LastError)) return;
        SessionRecording rec = pb.Recording;
        string banner = PlaybackHud.BannerFor(rec), description = PlaybackHud.DescriptionFor(rec);
        log.AppendLine("label: \"" + banner + "\" / \"" + description + "\"");
        Check(log, fails, count, "label says REPLAY of " + sessionId + ", assessed, chole_cvs, case_001",
            banner == "REPLAY of " + sessionId && description.Contains("assessed") && description.Contains("chole_cvs") && description.Contains("case_001"), banner);
        Check(log, fails, count, "five ghosts: grasper_L, grasper_R, hook, clip_applier, scissors",
            pb.Ghosts.Count == 5 && Ghost(pb, "grasper_L") != null && Ghost(pb, "grasper_R") != null && Ghost(pb, "hook") != null && Ghost(pb, "clip_applier") != null && Ghost(pb, "scissors") != null,
            pb.Ghosts.Count.ToString());
        PegTransferSceneBuilder board = UnityEngine.Object.FindAnyObjectByType<PegTransferSceneBuilder>(FindObjectsInactive.Include);
        Check(log, fails, count, "not a peg recording: the peg board is hidden and the scene note says instruments only",
            pb.BoardHidden && board != null && !board.gameObject.activeSelf && pb.SceneNote != null && pb.SceneNote.Contains("chole_cvs"), pb.SceneNote);
        Check(log, fails, count, "three recorded structure events are read", rec.Events.Count == 5 && rec.ErrorCount == 0, rec.Events.Count + " events, " + rec.ErrorCount + " errors");
        if (pb.Ghosts.Count != 5) return;

        pb.SetPaused(true);
        double[] times = { 0.5, 1.5, 2.2, 2.8, 3.5, 1.2, 0.0, 4.02 }; // forwards, then back
        foreach (double t in times)
        {
            pb.Seek(t, true);
            string want = RightTool(t), shown = "";
            for (int i = 0; i < pb.Ghosts.Count; i++)
            {
                PlaybackGhost g = pb.Ghosts[i];
                if (g.Present != g.Root.activeSelf) shown += "(" + g.ToolId + " Present and active disagree) ";
                if (g.Present) shown += g.ToolId + " ";
            }
            Check(log, fails, count, "at t=" + D(t) + " exactly grasper_L and " + want + " are shown", shown == (want == "grasper_R" ? "grasper_L grasper_R " : "grasper_L " + want + " "), shown);
            PlaybackGhost right = Ghost(pb, want);
            double tPose = System.Math.Min(t, 4.0); // the last pose line is at t = 4
            float dx = Mathf.Abs(right.Root.transform.position.x - (float)(0.02 + 0.01 * tPose));
            Check(log, fails, count, "at t=" + D(t) + " " + want + " is where it was recorded", dx <= 2e-5f, "x off by " + D(dx) + " m");
        }
        pb.Seek(1.5, true);
        Check(log, fails, count, "recorded contact is carried by the ghost (hook on cystic_duct, grasper_L on gallbladder)",
            Ghost(pb, "hook").Contact == "cystic_duct" && Ghost(pb, "grasper_L").Contact == "gallbladder" && Ghost(pb, "grasper_R").Contact == null);
        await WaitFrames(2);
        CheckLiveSceneOff(log, fails, count, "chole replay", hub, foldersBefore);

        pb.Stop(null);
        CheckToolsAtStart(log, fails, count);
        await WaitFrames(3);
        string sceneAfter = SceneState(hub);
        if (!Check(log, fails, count, "after Stop the scene is given back exactly, peg board included", sceneAfter == sceneBefore && !pb.IsReplaying && !pb.BoardHidden))
            log.AppendLine("scene before:\n" + sceneBefore.TrimEnd() + "\nscene after:\n" + sceneAfter.TrimEnd());
        CheckObjectsAtStart(log, fails, count);
    }
    finally
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (System.Exception) { }
    }
}

// ---- script ----------------------------------------------------------------------------------------------

var log = new StringBuilder();
var fails = new List<string>();
var count = new int[1];
TelemetryHub hub = TelemetryHub.Instance;
SessionPlayback pb = UnityEngine.Object.FindAnyObjectByType<SessionPlayback>();
PlaybackHud hud = UnityEngine.Object.FindAnyObjectByType<PlaybackHud>();
CaseView view = UnityEngine.Object.FindAnyObjectByType<CaseView>();
bool loopAtStart = pb != null && pb.Loop;

if (!Application.isPlaying || hub == null || pb == null || hud == null)
    Check(log, fails, count, "Play mode with the bootstrapped scene (TelemetryHub, SessionPlayback, PlaybackHud)", false,
        "playing=" + Application.isPlaying + " hub=" + (hub != null) + " playback=" + (pb != null) + " hud=" + (hud != null));
else if (hub.TaskRunning)
    Check(log, fails, count, "no live task is running (this check will not abort one)", false, "session " + hub.SessionId);
else if (view != null && (view.Showing || view.Busy))
    Check(log, fails, count, "the peg board is on screen, not the anatomy view", false);
else
{
    try
    {
        if (pb.IsReplaying) { pb.Stop(null); await WaitFrames(3); }
        if (await WaitFrames(2))
        {
            await PartOne(log, fails, count, hub, pb, hud);
            if (!pb.IsReplaying) await PartTwo(log, fails, count, hub, pb);
        }
        else Check(log, fails, count, "Play mode is advancing frames", false, "Time.frameCount did not change in 10 s");
    }
    catch (System.Exception e)
    {
        Check(log, fails, count, "no exception", false, e.ToString());
    }
    // Leave nothing behind, whatever happened above.
    if (pb.IsReplaying) { pb.Stop(null); log.AppendLine("note the replay was still running at the end and was stopped"); }
    pb.Loop = loopAtStart;
    Check(log, fails, count, "at the end: not replaying, no task running", !pb.IsReplaying && !hub.TaskRunning);
}

if (fails.Count > 0)
{
    log.AppendLine("failed checks:");
    foreach (string f in fails) log.AppendLine("  - " + f);
}
log.Append(fails.Count == 0 ? "PLAYBACK CHECK PASS (" + count[0] + " checks)" : "PLAYBACK CHECK FAIL (" + fails.Count + " of " + count[0] + " checks failed)");
return log.ToString();
