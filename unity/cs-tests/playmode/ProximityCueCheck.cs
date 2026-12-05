// Play mode check: the right hepatic artery proximity cue in chole_cvs practice mode (owner B).
// Lives outside Assets, so Unity never compiles it into the project. Run it in Play mode through script eval:
//   unity command --project-path <repo>/unity script eval --timeout 300 -- --file <abs>/ProximityCueCheck.cs --timeout 280
// Start the editor with -skipHome, -sessionsDir <dir> and -wsPort <free port>. Run it before CholeStepsAutopilot
// (whose last phase leaves the task in assessed mode, where the cue is off by design).
//
// No scripted demo: the right hand's tool (the de-energised hook the rack hands it at the start, or grasper_R) is placed
// by a scripted jump (TipBlocker.Forget) at points beside the artery, and the cue is read through ProximityWarning's
// public state. Checks:
//   - the cue is off while every tip is far from the artery;
//   - a tip 2 mm off the artery wall (under WarnGapM, 3 mm) raises it for right_hepatic_artery, once, with the card
//     line "Moving close to the right hepatic artery" and the "Safety warning" tag;
//   - a tip 3.5 mm off (between WarnGapM and ClearGapM) does not raise it;
//   - once the tip is back far away it clears (after MinShowS);
//   - the tip never touches the artery, and the cue opens no session and writes nothing (no task running).
// Prints PASS/FAILED lines and a last line "end:". Simulated training, not for clinical use.
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using SurgSim;
using SurgSim.Core;

var log = new StringBuilder();
CultureInfo inv = CultureInfo.InvariantCulture;
string Mm(float m) { return float.IsInfinity(m) ? "inf" : (m * 1000f).ToString("F2", inv); }
int fails = 0;
void Check(bool ok, string what) { if (!ok) fails++; log.AppendLine((ok ? "PASS " : "FAILED ") + what); }
async Task Frames(int n)
{
    int target = Time.frameCount + n;
    float t0 = Time.unscaledTime;
    while (Time.frameCount < target && Time.unscaledTime - t0 < 5f) await Task.Yield();
}
async Task<bool> WaitFor(System.Func<bool> cond, float timeout)
{
    float t0 = Time.unscaledTime;
    while (!cond())
    {
        if (Time.unscaledTime - t0 > timeout) return false;
        await Task.Yield();
    }
    return true;
}

CholeCvsTask task = CholeCvsTask.Instance;
TelemetryHub hub = TelemetryHub.Instance;
ProximityWarning pw = ProximityWarning.Instance;
if (task == null || hub == null || pw == null)
    return "SETUP FAILED task=" + (task != null) + " hub=" + (hub != null) + " warning=" + (pw != null) + "\nend: fails=1";
if (task.Busy) await WaitFor(() => !task.Busy, 60f);
if (!task.Active)
{
    if (hub.TaskRunning) return "SETUP FAILED another task is running\nend: fails=1";
    bool entered = await task.Enter();
    log.AppendLine("enter chole_cvs: " + entered + " case=" + task.CaseId);
    if (!entered) return log + "SETUP FAILED cannot enter chole_cvs\nend: fails=1";
}
else if (task.State != CholeCvsTask.TaskState.Idle) { task.Restart(); await Frames(3); }
await WaitFor(() => InstrumentRack.Instance != null && InstrumentRack.Instance.Ready, 10f);
await Frames(10);
log.AppendLine("case=" + task.CaseId + " mode=" + task.Mode + " state=" + task.State);
if (task.Mode == Ids.ModeAssessed) return log + "SETUP FAILED the task is in assessed mode; run this before CholeStepsAutopilot\nend: fails=1";

CholeScene s = task.Scene;
TubeModel rha = s.Tube(Ids.RightHepaticArtery);
InstrumentRack rack = InstrumentRack.Instance;
InstrumentBase inst = rack != null ? rack.HeldBy(task.Right) : null;
Grasper R = inst == null ? task.Right : null;
string toolName = inst != null ? inst.ToolId : R != null ? "grasper_R" : "none";
Check(rha != null && (inst != null || R != null), "case has a right_hepatic_artery tube and a right-hand tool (" + toolName + ")");
if (rha == null || (inst == null && R == null)) return log + "end: fails=" + fails;
if (inst != null) inst.ActionHeld = false; // never energised
Transform toolT = inst != null ? inst.transform : R.transform;
float TipR() { return inst != null ? inst.TipRadius : R.TipRadius; }
Vector3 Tip() { return inst != null ? inst.TipPosition : R.TipPosition; }
Vector3 GetTarget() { return inst != null ? inst.TargetPosition : R.TargetPosition; }
void SetTarget(Vector3 v) { if (inst != null) inst.TargetPosition = v; else R.TargetPosition = v; }

bool rackWas = rack != null && rack.enabled;
if (rack != null) rack.enabled = false; // the script holds the tool; no hotkeys meanwhile
Vector3 home = GetTarget();
var hits = new List<AnatomyStructure>();
bool touched = false;

float Wall(Vector3 c, Vector3 n)
{
    IReadOnlyList<CapsuleCollider> caps = rha.Capsules;
    if (caps == null || caps.Count == 0) return rha.Radius;
    for (float r = 0f; r < 0.012f; r += 0.0001f)
    {
        Vector3 p = c + n * r;
        bool inside = false;
        for (int i = 0; i < caps.Count && !inside; i++) if (caps[i] != null && ContactProbe.DistanceToCapsule(caps[i], p) <= 0f) inside = true;
        if (!inside) return r;
    }
    return rha.Radius;
}
bool Free(Vector3 p, float r)
{
    Physics.SyncTransforms();
    foreach (Collider c in Physics.OverlapSphere(p, r, ~0, QueryTriggerInteraction.Ignore))
        if (c != null && c.GetComponentInParent<Grasper>() == null && c.GetComponentInParent<InstrumentBase>() == null) return false;
    return true;
}
// A point at 'gap' off the artery wall, on the camera's side, whose tip sphere (plus 1 mm) overlaps nothing solid.
bool PointAt(float gap, out Vector3 p, out string how)
{
    p = Vector3.zero; how = null;
    Camera cam = s.TaskCamera;
    float[] ss = { 0.5f, 0.4f, 0.6f, 0.3f, 0.7f, 0.2f, 0.8f };
    float[] angles = { 0f, 30f, -30f, 60f, -60f, 90f, -90f };
    for (int a = 0; a < ss.Length; a++)
    {
        Vector3 c = rha.PointAt(ss[a]), t = rha.TangentAt(ss[a]);
        Vector3 toCam = cam != null ? (cam.transform.position - c).normalized : Vector3.back;
        Vector3 n0 = toCam - t * Vector3.Dot(toCam, t);
        if (n0.sqrMagnitude < 1e-8f) continue;
        n0.Normalize();
        for (int b = 0; b < angles.Length; b++)
        {
            Vector3 n = Quaternion.AngleAxis(angles[b], t) * n0;
            Vector3 q = c + n * (Wall(c, n) + TipR() + gap);
            if (!Free(q, TipR() + 0.001f)) continue;
            p = q;
            how = "s " + ss[a].ToString("0.0", inv) + ", " + angles[b].ToString("0", inv) + " deg";
            return true;
        }
    }
    return false;
}
// Puts the tip on 'to' (the tip is offset from the tool's origin; read again after the first jump).
async Task JumpTip(Vector3 to)
{
    for (int k = 0; k < 2; k++)
    {
        Vector3 off = Tip() - toolT.position;
        SetTarget(to - off);
        TipBlocker.Forget(toolT); // scripted jump, not a hand path
        await Frames(4);
    }
}
async Task Jump(Vector3 target)
{
    SetTarget(target);
    TipBlocker.Forget(toolT);
    await Frames(6);
}
void Touch()
{
    Physics.SyncTransforms();
    ContactProbe.Nearest(Tip(), TipR(), hits);
    foreach (AnatomyStructure a in hits) if (a != null && a.Id == Ids.RightHepaticArtery) touched = true;
}

try
{
    await Frames(5);
    Check(!pw.Showing, "cue off at the start (closest tip " + Mm(pw.NearestGap) + " mm)");
    int raised0 = pw.Raised;

    // 3.5 mm: inside ClearGapM but outside WarnGapM. Must not raise.
    Vector3 mid; string midHow;
    if (PointAt(0.0035f, out mid, out midHow))
    {
        await JumpTip(mid);
        Touch();
        float g = pw.NearestGap;
        await WaitFor(() => pw.Showing, 0.5f);
        Check(!pw.Showing, "tip " + Mm(g) + " mm off the wall (" + midHow + "): cue stays off (warn under " + Mm(ProximityWarning.WarnGapM) + " mm)");
        await Jump(home);
    }
    else log.AppendLine("note: no free point 3.5 mm off the artery; that case skipped");

    // 2 mm: under WarnGapM. Must raise for the artery, once.
    Vector3 near; string nearHow;
    bool have = PointAt(0.002f, out near, out nearHow);
    Check(have, "a free point 2 mm off the artery wall in view (" + (nearHow ?? "none") + ")");
    if (have)
    {
        await JumpTip(near);
        Touch();
        bool up = await WaitFor(() => pw.Showing, 1f);
        float g = pw.NearestGap;
        log.AppendLine(toolName + " tip placed " + Mm((Tip() - near).magnitude) + " mm from the asked point; gap to the wall " + Mm(g) + " mm");
        Check(up && pw.StructureId == Ids.RightHepaticArtery, "tip " + Mm(g) + " mm off the wall: cue on for " + pw.StructureId);
        Check(g < ProximityWarning.WarnGapM, "gap under WarnGapM (" + Mm(g) + " < " + Mm(ProximityWarning.WarnGapM) + " mm)");
        Check(ProximityWarning.Line(pw.StructureId) == "Moving close to the right hepatic artery", "card line \"" + ProximityWarning.Line(pw.StructureId) + "\"");
        Check(ProximityWarning.Tag == "Safety warning", "card tag \"" + ProximityWarning.Tag + "\"");
        GameObject card = GameObject.Find("Dextra.ProximityWarning");
        log.AppendLine("card canvas " + (card != null ? "present" : "not built (IMGUI fallback, shell off)") + ", shell=" + SurgSim.Shell.ShellState.Active);
        await Frames(30);
        Check(pw.Raised - raised0 == 1, "raised once (" + (pw.Raised - raised0) + ")");

        // Back home: clears after MinShowS.
        await Jump(home);
        bool down = await WaitFor(() => !pw.Showing, 3f);
        Check(down, "cue clears once the tip is back (closest tip " + Mm(pw.NearestGap) + " mm)");
    }
    Check(!touched, "the tip never touched the right hepatic artery");
    Check(!hub.TaskRunning && task.State == CholeCvsTask.TaskState.Idle, "no session opened, nothing written (state " + task.State + ")");
}
catch (System.Exception e) { log.AppendLine("EXCEPTION FAILED " + e); fails++; }
finally
{
    SetTarget(home);
    TipBlocker.Forget(toolT);
    if (rack != null) rack.enabled = rackWas;
}
await Frames(5);
log.AppendLine("end: fails=" + fails);
return log.ToString();
