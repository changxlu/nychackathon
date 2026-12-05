using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using SurgSim;

// Play mode check of critical_contact near close tubes (owner B; training only, never clinical). Run it
// with the peg board on screen and no task running:
//   unity command script eval --timeout 260 --project-path <repo>/unity -- --file <repo>/unity/cs-tests/playmode/CholeContactCheck.cs --timeout 240
// Takes about 20 to 40 s. The returned log ends with "CHOLE CONTACT CHECK PASS (n checks)" or
// "CHOLE CONTACT CHECK FAIL (k of n checks failed)" (failed checks listed above it). It writes one
// chole_cvs session per case and deletes each file after reading it.
//
// Why: the grasper used to decide its bite with a 3 mm sphere at the tip (6 mm across, twice the 3 mm
// blade width), so a closure beside a tube, or between two close tubes (case_004's duct and artery before
// A widened the gap), wrote critical_contact for structures the blades did not touch. The bite volume is
// now the closed jaw: a capsule of Grasper.BiteRadius from the tip back JawLength. Every critical structure
// inside it counts (a jaw spanning two tubes writes two lines). The energised hook is unchanged: every
// critical structure in its 1.5 mm sphere.
//
// Oracle: expected lines come from analytic geometry (segment-to-capsule distance against the tubes'
// capsule colliders), not from the code under test. Structures within 0.15 mm of the boundary are reported
// and not asserted either way.
// For case_001 (baseline) and case_004, in chole_cvs with the instrument rack paused:
//   1. grasper_L closes at the narrowest duct-artery midpoint outside the gallbladder, then 1 mm off the
//      duct toward the artery, then 1 mm off the artery toward the duct, then 2.25 mm off the duct toward
//      the artery (between the blade half-width and the old 3 mm sphere). Each closure writes exactly the
//      critical_contact lines the oracle predicts. In each case at least one spot must be one where the old
//      3 mm tip sphere and the jaw disagree, so the old over-report is exercised whatever A's geometry.
//   2. Where the capsule gap is under twice the hook radius, the energised hook at the midpoint writes
//      exactly the lines the oracle predicts for its sphere; elsewhere the log says it was not testable.

static async Task Hold(float secs) { float t0 = Time.unscaledTime; while (Time.unscaledTime - t0 < secs) await Task.Yield(); }
var log = new StringBuilder();
int checks = 0, failed = 0;
void Check(string what, bool ok) { checks++; if (!ok) failed++; log.AppendLine((ok ? "ok   " : "FAIL ") + what); }
string Mm(float m) { return (m * 1000f).ToString("F2", CultureInfo.InvariantCulture) + " mm"; }
string P(Vector3 v) { return "(" + (v.x * 1000f).ToString("F1", CultureInfo.InvariantCulture) + ", " + (v.y * 1000f).ToString("F1", CultureInfo.InvariantCulture) + ", " + (v.z * 1000f).ToString("F1", CultureInfo.InvariantCulture) + ") mm"; }
const float Band = 0.00015f;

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
// Closest distance between segments p1-q1 and p2-q2 (Ericson, Real-Time Collision Detection 5.1.9).
static float SegSeg(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
{
    Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
    float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r), s, t;
    if (a <= 1e-14f && e <= 1e-14f) return r.magnitude;
    if (a <= 1e-14f) { s = 0f; t = Mathf.Clamp01(f / e); }
    else
    {
        float c = Vector3.Dot(d1, r);
        if (e <= 1e-14f) { t = 0f; s = Mathf.Clamp01(-c / a); }
        else
        {
            float b = Vector3.Dot(d1, d2), denom = a * e - b * b;
            s = denom > 1e-18f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
            t = (b * s + f) / e;
            if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
            else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
        }
    }
    return ((p1 + d1 * s) - (p2 + d2 * t)).magnitude;
}
static List<Collider> Solid(AnatomyStructure s)
{
    return s.GetComponentsInChildren<Collider>(false).Where(c => c != null && c.enabled && !c.isTrigger && c.GetComponentInParent<AnatomyStructure>() == s).ToList();
}
// Surface distance from segment a-b (a point when a == b) to the structure's capsules.
static float SegToStructure(AnatomyStructure s, Vector3 a, Vector3 b)
{
    float d = float.MaxValue;
    foreach (var c in Solid(s).OfType<CapsuleCollider>()) { Seg(c, out Vector3 c0, out Vector3 c1, out float r); d = Mathf.Min(d, SegSeg(a, b, c0, c1) - r); }
    return d;
}
static float DistanceTo(List<Collider> cols, Vector3 p)
{
    float d = 0.05f;
    foreach (var c in cols) d = Mathf.Min(d, ContactProbe.Distance(c, p, 0.05f));
    return d;
}
static double LineT(string l)
{
    int i = l.IndexOf("\"t\":"); if (i < 0) return -1;
    int j = i + 4, k = j;
    while (k < l.Length && (char.IsDigit(l[k]) || l[k] == '.' || l[k] == '-' || l[k] == 'e' || l[k] == 'E')) k++;
    return double.Parse(l.Substring(j, k - j), CultureInfo.InvariantCulture);
}
// Telemetry t is rounded to the millisecond; TaskTime is read just before and after each action.
static bool InWindow(double t, double t0, double t1) { return t >= t0 - 0.002 && t <= t1 + 0.002; }
static string LineId(string l)
{
    const string key = "\"event\":\"critical_contact:";
    int i = l.IndexOf(key) + key.Length;
    return l.Substring(i, l.IndexOf('"', i) - i);
}

for (int i = 0; i < 300 && (TelemetryHub.Instance == null || CholeCvsTask.Instance == null); i++) await Task.Yield();
var hub = TelemetryHub.Instance;
var task = CholeCvsTask.Instance;
Check("TelemetryHub and CholeCvsTask present", hub != null && task != null);
if (hub == null || task == null) return log.ToString() + "CHOLE CONTACT CHECK FAIL (setup)";
if (task.Active || hub.TaskRunning) return log.ToString() + "CHOLE CONTACT CHECK FAIL (precondition: peg board on screen, no task running)";
var refresh = typeof(InstrumentBase).GetMethod("RefreshNow", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
Check("InstrumentBase.RefreshNow found", refresh != null);
string startCase = task.Config.CaseId;

foreach (string caseId in new[] { "case_001", "case_004" })
{
    log.AppendLine("== " + caseId);
    task.Config.CaseId = caseId;
    bool entered = await task.Enter();
    for (int i = 0; i < 600 && task.Busy; i++) await Task.Yield();
    await Hold(0.3f);
    Check(caseId + ": chole_cvs entered", entered && task.Active && task.CaseId == caseId);
    if (!(entered && task.Active && task.CaseId == caseId)) { if (task.Active) task.Leave(); continue; }

    var all = Object.FindObjectsByType<AnatomyStructure>(FindObjectsSortMode.None);
    var duct = all.FirstOrDefault(s => s.Id == "cystic_duct");
    var art = all.FirstOrDefault(s => s.Id == "cystic_artery");
    var gb = all.FirstOrDefault(s => s.Id == "gallbladder");
    var critical = all.Where(s => s.Critical).OrderBy(s => s.Id, System.StringComparer.Ordinal).ToList();
    Check(caseId + ": duct, artery and gallbladder present, duct and artery critical", duct != null && art != null && gb != null && duct.Critical && art.Critical);
    if (duct == null || art == null || gb == null) { task.Leave(); continue; }
    bool allCaps = critical.All(s => Solid(s).Count > 0 && Solid(s).All(c => c is CapsuleCollider));
    Check(caseId + ": every critical structure (" + string.Join(",", critical.Select(s => s.Id)) + ") uses capsule colliders, so the oracle applies", allCaps);
    if (!allCaps) { task.Leave(); continue; }
    var ductCaps = Solid(duct).OfType<CapsuleCollider>().ToList();
    var artCaps = Solid(art).OfType<CapsuleCollider>().ToList();
    var gbCols = Solid(gb);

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

    var rack = Object.FindFirstObjectByType<InstrumentRack>();
    bool rackWas = rack != null && rack.enabled;
    if (rack != null) rack.enabled = false; // it rewrites tool positions and ActionHeld every frame
    var g = task.Left;
    InstrumentBase.RaiseActionStarted(g);
    await Hold(0.2f);
    Check(caseId + ": session running", hub.TaskRunning);
    string path = hub.SessionPath;

    // 1. Grasper closures; each window is [t0, t1] in task time.
    Vector3 towards = (aOut - dOut).normalized;
    var spots = new List<(string name, Vector3 p)> { ("midpoint", midOut), ("1 mm off cystic_duct", dOut + towards * 0.001f), ("1 mm off cystic_artery", aOut - towards * 0.001f), ("2.25 mm off cystic_duct", dOut + towards * 0.00225f) };
    bool oldDiffers = false;
    var windows = new List<(string name, double t0, double t1, List<string> want, List<string> edge)>();
    foreach (var spot in spots)
    {
        g.TargetPosition = spot.p;
        await Hold(0.1f);
        Vector3 tip = g.TipPosition, hinge = tip - g.transform.forward * Grasper.JawLength;
        g.BiteSegment(out Vector3 bt, out Vector3 bh);
        bool segOk = (tip - spot.p).magnitude < 0.0001f && (bt - tip).magnitude < 0.00001f && (bh - hinge).magnitude < 0.00001f;
        Check(caseId + " " + spot.name + ": grasper_L tip placed (error " + Mm((tip - spot.p).magnitude) + "), bite segment is tip to tip - forward * JawLength", segOk);
        var want = new List<string>(); var edge = new List<string>(); var dists = new List<string>();
        foreach (var s in critical)
        {
            float d = SegToStructure(s, tip, hinge);
            dists.Add(s.Id + " " + Mm(d));
            if (Mathf.Abs(d - Grasper.BiteRadius) < Band) edge.Add(s.Id);
            else if (d < Grasper.BiteRadius) want.Add(s.Id);
        }
        // What the old rule (every critical structure within ContactRadius of the tip) would have written here.
        var oldWant = new List<string>(); bool oldEdge = false;
        foreach (var s in critical)
        {
            float d = SegToStructure(s, tip, tip);
            if (Mathf.Abs(d - Grasper.ContactRadius) < Band) oldEdge = true;
            else if (d < Grasper.ContactRadius) oldWant.Add(s.Id);
        }
        if (edge.Count == 0 && !oldEdge && !oldWant.SequenceEqual(want)) oldDiffers = true;
        log.AppendLine("     " + spot.name + ": jaw surface distance " + string.Join(", ", dists) + " -> expect [" + string.Join(",", want) + "]" + (edge.Count > 0 ? " borderline [" + string.Join(",", edge) + "]" : "") + "; old 3 mm tip sphere [" + string.Join(",", oldWant) + "]");
        double t0 = hub.TaskTime;
        g.SetClosed(true);
        await Hold(0.3f);
        g.SetClosed(false);
        await Hold(0.4f);
        windows.Add((spot.name, t0, hub.TaskTime, want, edge));
    }
    g.TargetPosition = g.Home;
    await Hold(0.1f);
    Check(caseId + ": the old 3 mm tip sphere and the jaw disagree at one or more spots (the old over-report is exercised)", oldDiffers);

    // 2. Hook in the narrowest pocket, where its sphere can hold both tubes.
    Hook hook = Object.FindObjectsByType<InstrumentBase>(FindObjectsInactive.Include, FindObjectsSortMode.None).OfType<Hook>().FirstOrDefault();
    bool hookGap = bestAll < 2f * Hook.TipRadiusM;
    (double t0, double t1, List<string> want, List<string> edge) hookWin = (-1, -1, null, null);
    if (hookGap && hook != null && refresh != null)
    {
        bool hookActive = hook.gameObject.activeSelf, hookVisible = hook.Visible;
        Vector3 hookHome = hook.TargetPosition;
        hook.gameObject.SetActive(true);
        hook.SetVisible(true);
        for (int k = 0; k < 5; k++) { refresh.Invoke(hook, null); hook.TargetPosition += midAll - hook.TipPosition; }
        refresh.Invoke(hook, null);
        Vector3 ht = hook.TipPosition;
        var want = new List<string>(); var edge = new List<string>(); var dists = new List<string>();
        foreach (var s in critical)
        {
            float d = SegToStructure(s, ht, ht);
            dists.Add(s.Id + " " + Mm(d));
            if (Mathf.Abs(d - Hook.TipRadiusM) < Band) edge.Add(s.Id);
            else if (d < Hook.TipRadiusM) want.Add(s.Id);
        }
        log.AppendLine("     hook at the narrowest midpoint (error " + Mm((ht - midAll).magnitude) + "): surface distance " + string.Join(", ", dists) + " -> expect [" + string.Join(",", want) + "]" + (edge.Count > 0 ? " borderline [" + string.Join(",", edge) + "]" : ""));
        double t0 = hub.TaskTime;
        hook.ActionHeld = true;
        await Hold(0.3f);
        hook.ActionHeld = false;
        await Hold(0.4f);
        hookWin = (t0, hub.TaskTime, want, edge);
        hook.TargetPosition = hookHome;
        refresh.Invoke(hook, null);
        hook.SetVisible(hookVisible);
        hook.gameObject.SetActive(hookActive);
    }
    else if (!hookGap) log.AppendLine("     hook double not testable here: narrowest capsule gap " + Mm(bestAll) + " >= " + Mm(2f * Hook.TipRadiusM));
    else Check(caseId + ": Hook instance found", hook != null);

    task.EndTask();
    await Hold(0.5f);
    if (rack != null) rack.enabled = rackWas;
    string[] lines = path != null && File.Exists(path) ? File.ReadAllLines(path) : new string[0];
    Check(caseId + ": session file written", lines.Length > 2);
    var crit = lines.Where(l => l.Contains("\"event\":\"critical_contact:")).ToList();
    foreach (var l in crit) log.AppendLine("     " + l);
    var gl = crit.Where(l => l.Contains("\"tool\":\"grasper_L\"")).ToList();
    var hl = crit.Where(l => l.Contains("\"tool\":\"hook\"")).ToList();
    foreach (var w in windows)
    {
        var got = gl.Where(l => InWindow(LineT(l), w.t0, w.t1)).Select(LineId).ToList();
        var strict = got.Where(id => !w.edge.Contains(id)).OrderBy(x => x, System.StringComparer.Ordinal).ToList();
        bool ok = strict.SequenceEqual(w.want) && got.Distinct().Count() == got.Count;
        Check(caseId + " " + w.name + ": grasper_L wrote [" + string.Join(",", got) + "], oracle [" + string.Join(",", w.want) + "]", ok);
    }
    Check(caseId + ": no grasper_L critical_contact outside the closure windows", gl.All(l => windows.Any(w => InWindow(LineT(l), w.t0, w.t1))));
    if (hookWin.want != null)
    {
        var got = hl.Select(LineId).ToList();
        var strict = got.Where(id => !hookWin.edge.Contains(id)).OrderBy(x => x, System.StringComparer.Ordinal).ToList();
        Check(caseId + " hook: wrote [" + string.Join(",", got) + "], oracle [" + string.Join(",", hookWin.want) + "] (every critical structure in its sphere)", strict.SequenceEqual(hookWin.want) && got.Distinct().Count() == got.Count);
    }
    try { if (path != null && File.Exists(path)) File.Delete(path); } catch (System.Exception) { }

    task.Leave();
    for (int i = 0; i < 300 && task.Active; i++) await Task.Yield();
    await Hold(0.3f);
}
task.Config.CaseId = startCase;
log.AppendLine(failed == 0 ? "CHOLE CONTACT CHECK PASS (" + checks + " checks)" : "CHOLE CONTACT CHECK FAIL (" + failed + " of " + checks + " checks failed)");
return log.ToString();
