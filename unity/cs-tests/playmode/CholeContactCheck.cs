using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using SurgSim;

// Play mode check of critical_contact between close tubes (owner B; training only, never clinical). Run it
// with the peg board on screen and no task running:
//   unity command script eval --timeout 260 --project-path <repo>/unity -- --file <repo>/unity/cs-tests/playmode/CholeContactCheck.cs --timeout 240
// Takes about 20 to 40 s. The returned log ends with "CHOLE CONTACT CHECK PASS (n checks)" or
// "CHOLE CONTACT CHECK FAIL (k of n checks failed)" (failed checks listed above it).
//
// Why: on case_004 the cystic duct and artery capsules are about 4 mm apart outside the gallbladder
// (case_001 about 7 mm), so the 3 mm grasper probe between them overlaps both. One jaw closure there
// used to write critical_contact for both; ContactProbe.NearestCritical now names one. The energised
// hook (1.5 mm probe) follows the same rule; it can overlap both only where the capsules are under 3 mm
// apart, which on case_004 is the pocket inside the gallbladder neck.
// For case_001 (baseline) and case_004, in chole_cvs with the instrument rack paused:
//   1. Static: at the narrowest duct-artery midpoint outside the gallbladder NearestCritical returns at
//      most one structure, and 1 mm off each tube toward the other it returns that tube.
//   2. Session: grasper_L closes at that midpoint. At most one critical_contact line from grasper_L, naming
//      NearestCritical's structure. On case_004 the probe must overlap both tubes, or the check proved nothing.
//   3. Session: where the capsule gap is under twice the hook radius, the energised hook at the midpoint
//      writes exactly one critical_contact line (skipped, and said so, where no such gap exists).

static async Task Hold(float secs) { float t0 = Time.unscaledTime; while (Time.unscaledTime - t0 < secs) await Task.Yield(); }
var log = new StringBuilder();
int checks = 0, failed = 0;
void Check(string what, bool ok) { checks++; if (!ok) failed++; log.AppendLine((ok ? "ok   " : "FAIL ") + what); }
string Mm(float m) { return (m * 1000f).ToString("F2") + " mm"; }
string P(Vector3 v) { return "(" + (v.x * 1000f).ToString("F1") + ", " + (v.y * 1000f).ToString("F1") + ", " + (v.z * 1000f).ToString("F1") + ") mm"; }

static void Seg(CapsuleCollider c, out Vector3 a, out Vector3 b, out float r)
{
    Transform t = c.transform;
    float s = Mathf.Abs(t.lossyScale.x);
    r = c.radius * s;
    float half = Mathf.Max(0f, c.height * s * 0.5f - r);
    Vector3 axis = c.direction == 0 ? t.right : c.direction == 1 ? t.up : t.forward;
    Vector3 ctr = t.TransformPoint(c.center);
    a = ctr - axis * half;
    b = ctr + axis * half;
}
static List<Collider> Solid(AnatomyStructure s)
{
    return s.GetComponentsInChildren<Collider>(false).Where(c => c != null && c.enabled && !c.isTrigger && c.GetComponentInParent<AnatomyStructure>() == s).ToList();
}
static float DistanceTo(List<Collider> cols, Vector3 p)
{
    float d = 0.05f;
    foreach (var c in cols) d = Mathf.Min(d, ContactProbe.Distance(c, p, 0.05f));
    return d;
}

for (int i = 0; i < 300 && (TelemetryHub.Instance == null || CholeCvsTask.Instance == null); i++) await Task.Yield();
var hub = TelemetryHub.Instance;
var task = CholeCvsTask.Instance;
Check("TelemetryHub and CholeCvsTask present", hub != null && task != null);
if (hub == null || task == null) return log.ToString() + "CHOLE CONTACT CHECK FAIL (setup)";
var refresh = typeof(InstrumentBase).GetMethod("RefreshNow", BindingFlags.Instance | BindingFlags.NonPublic);
string startCase = task.Config.CaseId;

foreach (string caseId in new[] { "case_001", "case_004" })
{
    log.AppendLine("== " + caseId);
    task.Config.CaseId = caseId;
    bool entered = await task.Enter();
    for (int i = 0; i < 600 && task.Busy; i++) await Task.Yield();
    await Hold(0.3f);
    Check(caseId + ": chole_cvs entered", entered && task.Active && task.CaseId == caseId);
    if (!(entered && task.Active)) continue;

    var all = Object.FindObjectsByType<AnatomyStructure>(FindObjectsSortMode.None);
    var duct = all.FirstOrDefault(s => s.Id == "cystic_duct");
    var art = all.FirstOrDefault(s => s.Id == "cystic_artery");
    var gb = all.FirstOrDefault(s => s.Id == "gallbladder");
    Check(caseId + ": duct, artery and gallbladder present, duct and artery critical", duct != null && art != null && gb != null && duct.Critical && art.Critical);
    if (duct == null || art == null || gb == null) { task.Leave(); continue; }
    var ductCaps = Solid(duct).OfType<CapsuleCollider>().ToList();
    var artCaps = Solid(art).OfType<CapsuleCollider>().ToList();
    var gbCols = Solid(gb);
    log.AppendLine("     colliders: duct " + ductCaps.Count + " capsules, artery " + artCaps.Count + " capsules, gallbladder " + string.Join("+", gbCols.Select(c => c.GetType().Name)));
    Check(caseId + ": duct and artery use capsule colliders", ductCaps.Count > 0 && artCaps.Count > 0);
    if (ductCaps.Count == 0 || artCaps.Count == 0) { task.Leave(); continue; }

    // Narrowest gap between the two capsule chains, overall and with the midpoint outside the gallbladder.
    float bestAll = float.MaxValue, bestOut = float.MaxValue;
    Vector3 midAll = default, midOut = default, dOut = default, aOut = default;
    foreach (var cd in ductCaps) foreach (var ca in artCaps)
    {
        Seg(cd, out Vector3 a0, out Vector3 a1, out float ra);
        Seg(ca, out Vector3 b0, out Vector3 b1, out float rb);
        for (int k = 0; k <= 64; k++)
        {
            Vector3 pa = Vector3.Lerp(a0, a1, k / 64f);
            Vector3 pb = ContactProbe.ClosestOnSegment(b0, b1, pa);
            pa = ContactProbe.ClosestOnSegment(a0, a1, pb);
            pb = ContactProbe.ClosestOnSegment(b0, b1, pa);
            Vector3 dir = (pb - pa).normalized;
            float gap = (pb - pa).magnitude - ra - rb;
            Vector3 sd = pa + dir * ra, sa = pb - dir * rb, mid = 0.5f * (sd + sa);
            if (gap < bestAll) { bestAll = gap; midAll = mid; }
            if (gap < bestOut && DistanceTo(gbCols, mid) > 0.0005f) { bestOut = gap; midOut = mid; dOut = sd; aOut = sa; }
        }
    }
    log.AppendLine("     narrowest capsule gap " + Mm(bestAll) + " at " + P(midAll) + "; outside the gallbladder " + Mm(bestOut) + " at " + P(midOut));
    Check(caseId + ": found a duct-artery gap outside the gallbladder", bestOut < 0.05f);

    // 1. Static.
    var under = new List<AnatomyStructure>();
    ContactProbe.Nearest(midOut, Grasper.ContactRadius, under);
    bool both = under.Contains(duct) && under.Contains(art);
    var pick = ContactProbe.NearestCritical(midOut, Grasper.ContactRadius, under);
    log.AppendLine("     grasper probe at the midpoint holds [" + string.Join(",", under.Select(s => s.Id).OrderBy(x => x)) + "], nearest critical " + (pick != null ? pick.Id : "none"));
    if (caseId == "case_004") Check(caseId + ": the 3 mm probe at the midpoint overlaps both tubes (the double case is exercised)", both);
    Check(caseId + ": NearestCritical names one tube when both are in the probe", !both || pick == duct || pick == art);
    Vector3 towards = (aOut - dOut).normalized;
    foreach (var (s, p) in new[] { (duct, dOut + towards * 0.001f), (art, aOut - towards * 0.001f) })
    {
        var u = new List<AnatomyStructure>();
        ContactProbe.Nearest(p, Grasper.ContactRadius, u);
        var n = ContactProbe.NearestCritical(p, Grasper.ContactRadius, u);
        Check(caseId + ": 1 mm off " + s.Id + " toward the other tube, NearestCritical is " + s.Id + " (got " + (n != null ? n.Id : "none") + ")", n == s);
    }

    // 2 and 3. Session.
    var rack = Object.FindFirstObjectByType<InstrumentRack>();
    bool rackWas = rack != null && rack.enabled;
    if (rack != null) rack.enabled = false; // it rewrites tool positions and ActionHeld every frame
    var g = task.Left;
    InstrumentBase.RaiseActionStarted(g);
    await Hold(0.2f);
    Check(caseId + ": session running", hub.TaskRunning);
    string path = hub.SessionPath;

    g.TargetPosition = midOut;
    await Hold(0.1f);
    Check(caseId + ": grasper_L tip at the midpoint (error " + Mm((g.TipPosition - midOut).magnitude) + ")", (g.TipPosition - midOut).magnitude < 0.0001f);
    g.SetClosed(true);
    await Hold(0.3f);
    g.SetClosed(false);
    await Hold(0.4f);
    g.TargetPosition = g.Home;
    await Hold(0.1f);

    bool hookRan = false;
    Hook hook = Object.FindObjectsByType<InstrumentBase>(FindObjectsInactive.Include, FindObjectsSortMode.None).OfType<Hook>().FirstOrDefault();
    if (bestAll < 2f * Hook.TipRadiusM && hook != null && refresh != null)
    {
        bool hookActive = hook.gameObject.activeSelf, hookVisible = hook.Visible;
        Vector3 hookHome = hook.TargetPosition;
        hook.gameObject.SetActive(true);
        hook.SetVisible(true);
        for (int k = 0; k < 5; k++) { refresh.Invoke(hook, null); hook.TargetPosition += midAll - hook.TipPosition; }
        refresh.Invoke(hook, null);
        var hu = new List<AnatomyStructure>();
        ContactProbe.Nearest(hook.TipPosition, Hook.TipRadiusM, hu);
        log.AppendLine("     hook probe at the narrowest midpoint (error " + Mm((hook.TipPosition - midAll).magnitude) + ") holds [" + string.Join(",", hu.Select(s => s.Id).OrderBy(x => x)) + "]");
        Check(caseId + ": the 1.5 mm hook probe overlaps both tubes there", hu.Contains(duct) && hu.Contains(art));
        hook.ActionHeld = true;
        await Hold(0.3f);
        hook.ActionHeld = false;
        await Hold(0.4f);
        hook.TargetPosition = hookHome;
        refresh.Invoke(hook, null);
        hook.SetVisible(hookVisible);
        hook.gameObject.SetActive(hookActive);
        hookRan = true;
    }
    else log.AppendLine("     hook double not testable here: narrowest capsule gap " + Mm(bestAll) + " >= " + Mm(2f * Hook.TipRadiusM));

    task.EndTask();
    await Hold(0.5f);
    if (rack != null) rack.enabled = rackWas;
    string[] lines = path != null && File.Exists(path) ? File.ReadAllLines(path) : new string[0];
    Check(caseId + ": session file written", lines.Length > 2);
    var gl = lines.Where(l => l.Contains("\"event\":\"critical_contact:") && l.Contains("\"tool\":\"grasper_L\"")).ToList();
    var hl = lines.Where(l => l.Contains("\"event\":\"critical_contact:") && l.Contains("\"tool\":\"hook\"")).ToList();
    foreach (var l in gl.Concat(hl)) log.AppendLine("     " + l);
    int want = pick != null ? 1 : 0;
    Check(caseId + ": grasper_L wrote " + want + " critical_contact line(s), got " + gl.Count, gl.Count == want);
    if (pick != null && gl.Count == 1) Check(caseId + ": the line names " + pick.Id, gl[0].Contains("critical_contact:" + pick.Id + "\""));
    if (hookRan) Check(caseId + ": the energised hook wrote exactly one critical_contact line, got " + hl.Count, hl.Count == 1);

    task.Leave();
    for (int i = 0; i < 300 && task.Active; i++) await Task.Yield();
    await Hold(0.3f);
}
task.Config.CaseId = startCase;
log.AppendLine(failed == 0 ? "CHOLE CONTACT CHECK PASS (" + checks + " checks)" : "CHOLE CONTACT CHECK FAIL (" + failed + " of " + checks + " checks failed)");
return log.ToString();
