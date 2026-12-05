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
// blade width), so a closure beside a tube wrote critical_contact for a structure the blades did not
// touch, and it missed tubes the visible jaw closed on further back. The bite is now what the visible jaw
// parts pass through while they close (ContactProbe.InClosingJaws): owner A's model jaws while the model
// is on the grasper, else B's two blades. Every critical structure in that sweep counts. The energised
// hook is unchanged: every critical structure in its 1.5 mm sphere.
//
// Oracle: expected lines come from analytic geometry, not from the code under test. The jaw parts are
// read from what is drawn (model jaw nodes, or the JawUpper and JawLower blades, whichever renders): a box
// around each part's meshes, its hinge, and its open and closed rotations captured from one closure at
// Home. Each part is swept from open to closed in 120 steps against the tubes' capsule colliders (exact
// segment-to-box distance). Structures within 0.15 mm of touching are reported and not asserted.
// For case_001 and case_004, in chole_cvs with the instrument rack paused:
//   1. grasper_L closes, jaw fully open, at the narrowest duct-artery midpoint outside the gallbladder,
//      1 mm off the duct toward the artery, 1 mm off the artery toward the duct, 2.25 mm off the duct
//      toward the artery, and at one spot in front of a tube where the old 3 mm tip sphere and the swept
//      jaw must disagree (found by prediction), so the old rule's error is exercised whatever A's
//      geometry. Each closure writes exactly the critical_contact lines the oracle predicts.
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
// Distance from segment p-q to the oriented box (centre c, half extents h, rotation r); 0 when they meet.
// The distance from a point moving along a segment to a convex box is convex in t: golden-section search.
static float SegBox(Vector3 p, Vector3 q, Vector3 c, Vector3 h, Quaternion r)
{
    Quaternion inv = Quaternion.Inverse(r);
    Vector3 lp = inv * (p - c), lq = inv * (q - c);
    float F(float t)
    {
        Vector3 x = Vector3.Lerp(lp, lq, t);
        return new Vector3(Mathf.Max(Mathf.Abs(x.x) - h.x, 0f), Mathf.Max(Mathf.Abs(x.y) - h.y, 0f), Mathf.Max(Mathf.Abs(x.z) - h.z, 0f)).magnitude;
    }
    const float G = 0.6180339887f;
    float lo = 0f, hi = 1f, m1 = hi - G, m2 = G, f1 = F(m1), f2 = F(m2);
    for (int i = 0; i < 60; i++)
    {
        if (f1 <= f2) { hi = m2; m2 = m1; f2 = f1; m1 = hi - G * (hi - lo); f1 = F(m1); }
        else { lo = m1; m1 = m2; f1 = f2; m2 = lo + G * (hi - lo); f2 = F(m2); }
    }
    return Mathf.Min(Mathf.Min(F(0f), F(1f)), Mathf.Min(f1, f2));
}
// Box around every mesh under the node, in the node's frame, scaled to meters.
static bool NodeBox(Transform node, out Vector3 centre, out Vector3 half)
{
    var b = new Bounds(); bool any = false;
    Matrix4x4 toNode = node.worldToLocalMatrix;
    foreach (var mf in node.GetComponentsInChildren<MeshFilter>(true))
    {
        if (mf.sharedMesh == null) continue;
        Matrix4x4 m = toNode * mf.transform.localToWorldMatrix;
        Bounds mb = mf.sharedMesh.bounds;
        for (int k = 0; k < 8; k++)
        {
            Vector3 pt = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1f : 1f, (k & 2) == 0 ? -1f : 1f, (k & 4) == 0 ? -1f : 1f)));
            if (!any) { b = new Bounds(pt, Vector3.zero); any = true; } else b.Encapsulate(pt);
        }
    }
    Vector3 s = node.lossyScale; s = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
    centre = Vector3.Scale(b.center, s); half = Vector3.Scale(b.extents, s);
    return any;
}
// Surface distance from the structure's capsules to the jaw parts swept from open to closed, with the
// grasper tip at tip and rotation rot. Below zero they meet (the value is not a depth).
static float SweepDist(AnatomyStructure s, Vector3 tip, Quaternion rot, List<(Vector3 hinge, Vector3 centre, Vector3 half, Quaternion open, Quaternion closed)> parts)
{
    float d = float.MaxValue;
    foreach (var c in Solid(s).OfType<CapsuleCollider>())
    {
        Seg(c, out Vector3 c0, out Vector3 c1, out float r);
        foreach (var part in parts)
        {
            Vector3 hinge = tip + rot * part.hinge;
            for (int k = 0; k <= 120; k++)
            {
                Quaternion q = rot * Quaternion.Slerp(part.open, part.closed, k / 120f);
                d = Mathf.Min(d, SegBox(c0, c1, hinge + q * part.centre, part.half, q) - r);
                if (d < -0.001f) return d;
            }
        }
    }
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
    Vector3 midAll = default, midOut = default, dOut = default, aOut = default, dAx = default, aAx = default;
    float dR = 0f, aR = 0f;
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
            if (gap < bestOut && DistanceTo(gbCols, mid) > 0.0005f) { bestOut = gap; midOut = mid; dOut = sd; aOut = sa; dAx = pa; aAx = pb; dR = ra; aR = rb; }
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

    var windows = new List<(string name, double t0, double t1, List<string> want, List<string> edge)>();
    string Expect(Vector3 tip, Quaternion rot, List<(Vector3 hinge, Vector3 centre, Vector3 half, Quaternion open, Quaternion closed)> jp,
                  List<string> want, List<string> edge, List<string> oldWant, out bool oldEdge)
    {
        var dists = new List<string>();
        oldEdge = false;
        foreach (var s in critical)
        {
            float d = SweepDist(s, tip, rot, jp);
            dists.Add(s.Id + " " + Mm(d));
            if (Mathf.Abs(d) < Band) edge.Add(s.Id);
            else if (d < 0f) want.Add(s.Id);
            // The old rule: every critical structure within ContactRadius of the tip.
            float o = SegToStructure(s, tip, tip);
            if (Mathf.Abs(o - Grasper.ContactRadius) < Band) oldEdge = true;
            else if (o < Grasper.ContactRadius) oldWant.Add(s.Id);
        }
        return "swept jaw surface distance " + string.Join(", ", dists) + " -> expect [" + string.Join(",", want) + "]"
             + (edge.Count > 0 ? " borderline [" + string.Join(",", edge) + "]" : "") + "; old 3 mm tip sphere [" + string.Join(",", oldWant) + "]";
    }

    // 0. The visible jaw parts, read from what is drawn: owner A's model jaws while the model is on this
    //    grasper, else the two blades. Open pose now, closed pose from one closure at Home.
    ToolModel model = g.GetComponentsInChildren<ToolModel>(true).FirstOrDefault(m => m.JawCount > 0);
    Transform blade = g.transform.Find("JawUpper/Blade");
    Renderer bladeR = blade != null ? blade.GetComponent<Renderer>() : null;
    var nodes = model != null ? Enumerable.Range(0, model.JawCount).Select(i => model.JawNode(i)).ToList()
                              : new List<Transform> { g.transform.Find("JawUpper"), g.transform.Find("JawLower") };
    Check(caseId + ": jaw parts are the visible ones (" + (model != null ? "owner A's model, " + model.JawCount + " jaws" : "B's two blades") + ")",
          nodes.All(n => n != null) && bladeR != null && bladeR.enabled == (model == null));
    TipBlocker.Forget(g.transform); // a scripted placement, not hand motion
    g.TargetPosition = g.Home;
    await Hold(0.3f);
    Check(caseId + ": jaw fully open before the calibration closure", g.Jaw > 0.99f);
    Vector3 calTip = g.TipPosition; Quaternion calRot = g.transform.rotation, calInv = Quaternion.Inverse(calRot);
    var openRel = nodes.Select(n => calInv * n.rotation).ToList();
    var hingeRel = nodes.Select(n => calInv * (n.position - calTip)).ToList();
    double c0 = hub.TaskTime;
    g.SetClosed(true);
    await Hold(0.3f);
    bool calClosed = g.Jaw < 0.01f && (g.TipPosition - calTip).magnitude < 1e-6f && Quaternion.Angle(g.transform.rotation, calRot) < 0.01f;
    var parts = new List<(Vector3 hinge, Vector3 centre, Vector3 half, Quaternion open, Quaternion closed)>();
    bool boxesOk = true, hingesStill = true;
    for (int i = 0; i < nodes.Count; i++)
    {
        boxesOk &= NodeBox(nodes[i], out Vector3 ctr, out Vector3 half);
        hingesStill &= (calInv * (nodes[i].position - calTip) - hingeRel[i]).magnitude < 1e-6f;
        parts.Add((hingeRel[i], ctr, half, openRel[i], calInv * nodes[i].rotation));
        log.AppendLine("     jaw part " + nodes[i].name + ": box " + Mm(2f * half.x) + " x " + Mm(2f * half.y) + " x " + Mm(2f * half.z)
                       + ", hinge " + Mm(hingeRel[i].magnitude) + " behind the tip, turns " + Quaternion.Angle(openRel[i], parts[i].closed).ToString("F1", CultureInfo.InvariantCulture) + " deg to close");
    }
    g.SetClosed(false);
    await Hold(0.4f);
    Check(caseId + ": calibration closure: jaw closed in place, every part has meshes, hinges did not move", calClosed && boxesOk && hingesStill);
    {
        var want = new List<string>(); var edge = new List<string>(); var oldW = new List<string>();
        log.AppendLine("     calibration at Home: " + Expect(calTip, calRot, parts, want, edge, oldW, out bool _));
        windows.Add(("calibration closure at Home", c0, hub.TaskTime, want, edge));
    }

    // 1. Grasper closures; each window is [t0, t1] in task time. The last spot is one in front of a tube
    //    where the old rule and the swept jaw are predicted to disagree.
    Vector3 towards = (aOut - dOut).normalized;
    var spots = new List<(string name, Vector3 p)> { ("midpoint", midOut), ("1 mm off cystic_duct", dOut + towards * 0.001f), ("1 mm off cystic_artery", aOut - towards * 0.001f), ("2.25 mm off cystic_duct", dOut + towards * 0.00225f) };
    string chosen = null;
    foreach (float k in new[] { 0.0020f, 0.0024f, 0.0028f })
        foreach (var (id, ax, rad) in new[] { ("cystic_duct", dAx, dR), ("cystic_artery", aAx, aR) })
        {
            if (chosen != null) break;
            Vector3 cand = ax - (ax - g.Pivot).normalized * (rad + k);
            Quaternion candRot = Quaternion.LookRotation((cand - g.Pivot).normalized, Vector3.up);
            var want = new List<string>(); var edge = new List<string>(); var oldW = new List<string>();
            string why = Expect(cand, candRot, parts, want, edge, oldW, out bool oldE);
            string name = (k * 1000f).ToString("F1", CultureInfo.InvariantCulture) + " mm in front of " + id;
            log.AppendLine("     candidate " + name + ": " + why);
            if (edge.Count == 0 && !oldE && !oldW.SequenceEqual(want)) { chosen = name; spots.Add(("old rule differs, " + name, cand)); }
        }
    if (chosen == null) log.AppendLine("     no candidate where the old rule and the swept jaw disagree");

    bool oldDiffers = false;
    foreach (var spot in spots)
    {
        TipBlocker.Forget(g.transform); // a scripted placement, not hand motion
        g.TargetPosition = spot.p;
        await Hold(0.1f);
        Vector3 tip = g.TipPosition; Quaternion rot = g.transform.rotation;
        Check(caseId + " " + spot.name + ": grasper_L tip placed (error " + Mm((tip - spot.p).magnitude) + "), jaw fully open", (tip - spot.p).magnitude < 0.0001f && g.Jaw > 0.99f);
        var want = new List<string>(); var edge = new List<string>(); var oldWant = new List<string>();
        string why = Expect(tip, rot, parts, want, edge, oldWant, out bool oldEdge);
        if (edge.Count == 0 && !oldEdge && !oldWant.SequenceEqual(want)) oldDiffers = true;
        log.AppendLine("     " + spot.name + ": " + why);
        double t0 = hub.TaskTime;
        g.SetClosed(true);
        await Hold(0.3f);
        g.SetClosed(false);
        await Hold(0.4f);
        windows.Add((spot.name, t0, hub.TaskTime, want, edge));
    }
    TipBlocker.Forget(g.transform); // a scripted placement, not hand motion
    g.TargetPosition = g.Home;
    await Hold(0.1f);
    Check(caseId + ": the old 3 mm tip sphere and the swept jaw disagree at one or more spots (the old rule's error is exercised)", oldDiffers);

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
        for (int k = 0; k < 5; k++) { TipBlocker.Forget(hook.transform); refresh.Invoke(hook, null); hook.TargetPosition += midAll - hook.TipPosition; }
        TipBlocker.Forget(hook.transform);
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
        TipBlocker.Forget(hook.transform); // a scripted placement, not hand motion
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
