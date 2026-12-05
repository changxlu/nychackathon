// Play mode autopilot for chole_cvs steps 1 to 8 (owner B, team chole-steps). Lives outside Assets, so
// Unity never compiles it into the project. Run it in Play mode through script eval, for example:
//   unity command script eval --timeout 420 --project-path <repo>/unity -- --file <abs path>/CholeStepsAutopilot.cs --timeout 400
// Start the editor with -wsPort <free port> (8765 may belong to another editor) and -sessionsDir <dir>.
//
// Phase 1, clean run: open chole_cvs if needed, retract the gallbladder with grasper_L, remove every
//   simulated covering-tissue patch with the energised hook, wait for the simulated CVS proxies (other
//   pull directions are tried if they do not hold), clip both cystic tubes, divide both between their
//   clips with the scissors; the task must end itself. The session file must hold each of the 8 steps once.
// Phase 2, flawed run: restart, retract, skip dissection, one clip and a scissors cut on cystic_duct,
//   end with EndTask. The file must hold clip_placed and cut for the duct and none of the steps that
//   need dissection, two clips or clips on both sides.
// Phase 3: in assessed mode no part draws HUD text (Contract 4).
//
// A check that does not hold writes a line containing "FAILED". The last line starts with "end:".
// Parts are read only through the public API fixed in the team plan (DissectionPatches, CvsProxies,
// TubeClips, TubeDivision). Tools are driven by method calls; the rack is disabled while the script sets
// an instrument's TargetPosition and ActionHeld, and enabled again after every phase.
// Simulated training. Not for clinical use. No number here is a clinical threshold or a technique.
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SurgSim;
using SurgSim.Core;

static string F(float v) { return v.ToString("F3", CultureInfo.InvariantCulture); }

static string V(Vector3 v)
{
    CultureInfo inv = CultureInfo.InvariantCulture;
    return "(" + v.x.ToString("F4", inv) + "," + v.y.ToString("F4", inv) + "," + v.z.ToString("F4", inv) + ")";
}

static async Task Hold(float secs)
{
    float t0 = Time.unscaledTime;
    while (Time.unscaledTime - t0 < secs) await Task.Yield();
}

static async Task Frames(int n)
{
    int target = Time.frameCount + n;
    float t0 = Time.unscaledTime;
    while (Time.frameCount < target && Time.unscaledTime - t0 < 5f) await Task.Yield();
}

static async Task<bool> WaitFor(System.Func<bool> cond, float timeout)
{
    float t0 = Time.unscaledTime;
    while (!cond())
    {
        if (Time.unscaledTime - t0 > timeout) return false;
        await Task.Yield();
    }
    return true;
}

static async Task MoveGrasper(Grasper g, Vector3 to, float secs)
{
    Vector3 from = g.TargetPosition;
    float t0 = Time.unscaledTime;
    while (true)
    {
        float u = secs > 0f ? Mathf.Clamp01((Time.unscaledTime - t0) / secs) : 1f;
        float e = u * u * (3f - 2f * u);
        g.TargetPosition = Vector3.Lerp(from, to, e);
        await Task.Yield();
        if (u >= 1f) break;
    }
}

static async Task MoveTool(InstrumentBase inst, Vector3 to, float secs)
{
    Vector3 from = inst.TargetPosition;
    float t0 = Time.unscaledTime;
    while (true)
    {
        float u = secs > 0f ? Mathf.Clamp01((Time.unscaledTime - t0) / secs) : 1f;
        float e = u * u * (3f - 2f * u);
        inst.TargetPosition = Vector3.Lerp(from, to, e);
        await Task.Yield();
        if (u >= 1f) break;
    }
}

// Puts the instrument's TipPosition (its probe centre) on 'want'. The probe sits off the transform
// origin and the shaft turns with TargetPosition, so the offset is read again after each move.
// Like a hand: pull back toward the port, line up 25 mm out from the target along the port-to-target
// line, then go in along the shaft, so the tip does not drag across tissue between targets.
static async Task PlaceTip(InstrumentBase inst, Vector3 want, float secs)
{
    Vector3 toPort = inst.Pivot - want;
    if (toPort.sqrMagnitude > 1e-8f)
    {
        Vector3 standoff = want + toPort.normalized * 0.025f;
        Vector3 off0 = inst.TipPosition - inst.transform.position;
        Vector3 back = inst.TipPosition + (inst.Pivot - inst.TipPosition).normalized * 0.015f;
        await MoveTool(inst, back - off0, secs * 0.25f);
        await MoveTool(inst, standoff - off0, secs * 0.35f);
        secs *= 0.4f;
    }
    for (int k = 0; k < 3; k++)
    {
        Vector3 offset = inst.TipPosition - inst.transform.position;
        // Last two passes: a scripted placement (TipBlocker.Forget, as NeckPull does), so the tip lands on the
        // target even where TipBlocker would stop a hand path at a neighbouring organ. The check tests the step
        // rules; whether a hand can reach each target with blocking on is not tested here.
        // CHOLE_HAND_PATHS=1: no scripted placements, every move is a hand path through the blocker.
        if (k > 0 && !HandPaths) TipBlocker.Forget(inst.transform);
        await MoveTool(inst, want - offset, k == 0 ? secs : 0f);
        await Frames(1);
    }
    if (HandPaths)
    {
        float err = (inst.TipPosition - want).magnitude;
        if (err > 0.001f)
        {
            Vector3 origin = inst.transform.position, goalOrigin = want - (inst.TipPosition - inst.transform.position);
            Collider tipHit = TipBlocker.TipBlockerOnPath(origin, goalOrigin, inst.transform, null, null);
            Collider shaftHit = TipBlocker.ShaftBlocker(goalOrigin, inst.transform, null, null, inst.Pivot, 0.013f);
            HandLog.AppendLine("HAND SHORT " + inst.ToolId + " err=" + F(err) + " want=" + V(want)
                + " tipBlockedBy=" + Who(tipHit) + " shaftAtGoal=" + Who(shaftHit));
        }
    }
}

static readonly bool HandPaths = System.Environment.GetEnvironmentVariable("CHOLE_HAND_PATHS") == "1";
static readonly StringBuilder HandLog = new StringBuilder();
static string Who(Collider c)
{
    if (c == null) return "none";
    AnatomyStructure a = c.GetComponentInParent<AnatomyStructure>();
    return a != null ? a.Id + "(" + c.name + ")" : c.name;
}

static bool InBox(Vector3 p, Vector3 min, Vector3 max)
{
    return p.x >= min.x && p.x <= max.x && p.y >= min.y && p.y <= max.y && p.z >= min.z && p.z <= max.z;
}

static Vector3 ClampBox(Vector3 p, Vector3 min, Vector3 max)
{
    return new Vector3(Mathf.Clamp(p.x, min.x, max.x), Mathf.Clamp(p.y, min.y, max.y), Mathf.Clamp(p.z, min.z, max.z));
}

// Fundus-end gallbladder capsule centre (where the gallbladder is now), as in the earlier capture driver.
static Vector3 GrabGuess(CholeScene s)
{
    if (s.GallbladderCapsules.Count > 0 && s.GallbladderCapsules[0] != null) return s.GallbladderCapsules[0].bounds.center;
    return s.CurrentFundusEnd;
}

// First pull direction whose middle and end tip positions stay inside the reach box (DesktopInput
// clamps grasper_L to it every frame), or 0.
static int PreferredDir(CholeScene s, Vector3[] dirs, float deg)
{
    Vector3 v = ClampBox(GrabGuess(s), s.ReachMin, s.ReachMax) - s.NeckPivot;
    for (int i = 0; i < dirs.Length; i++)
    {
        Vector3 axis = Vector3.Cross(v, dirs[i]);
        if (axis.sqrMagnitude < 1e-10f) continue;
        axis.Normalize();
        Vector3 mid = s.NeckPivot + Quaternion.AngleAxis(deg * 0.5f, axis) * v;
        Vector3 end = s.NeckPivot + Quaternion.AngleAxis(deg, axis) * v;
        if (InBox(mid, s.ReachMin, s.ReachMax) && InBox(end, s.ReachMin, s.ReachMax)) return i;
    }
    return 0;
}

static async Task<bool> Grab(CholeCvsTask task, Grasper L, StringBuilder log)
{
    CholeScene s = task.Scene;
    GallbladderRetraction r = task.Retraction;
    if (s == null || r == null || L == null) { log.AppendLine("GRAB FAILED no scene, retraction or grasper_L"); return false; }
    if (r.IsHeld && L.HeldStructure == s.Gallbladder) return true;
    if (L.Closed) { L.SetClosed(false); await Frames(2); }
    await WaitFor(() => r.AngleDeg < 1f, 3f); // a released gallbladder swings back to rest first
    Vector3 c = GrabGuess(s);
    Vector3[] tries =
    {
        Vector3.zero, new Vector3(0f, 0.006f, 0f), new Vector3(0f, -0.006f, 0f), new Vector3(0f, 0f, -0.008f),
        new Vector3(0.006f, 0f, -0.006f), new Vector3(-0.006f, 0.004f, -0.006f),
    };
    var sb = new StringBuilder("grab cap0=" + V(c));
    for (int k = 0; k < tries.Length; k++)
    {
        if (L.Closed) { L.SetClosed(false); await Frames(2); }
        await MoveGrasper(L, ClampBox(c + tries[k], s.ReachMin, s.ReachMax), 0.4f);
        await Frames(2);
        L.SetClosed(true); // the first tool action starts the session
        await Frames(3);
        bool held = r.IsHeld && L.HeldStructure == s.Gallbladder;
        sb.Append(" | try " + V(tries[k]) + " held=" + held);
        if (held)
        {
            log.AppendLine(sb.ToString() + " tip=" + V(L.TipPosition) + " running=" + task.Running);
            return true;
        }
    }
    log.AppendLine("GRAB FAILED " + sb.ToString() + " visible=" + L.gameObject.activeInHierarchy + " running=" + task.Running);
    return false;
}

// Grabs, then turns the grab point about NeckPivot by 'deg' toward 'dir' over 1 s. The tip stays at
// the grab radius from the pivot, so a legal pull cannot slip.
static async Task<bool> Retract(CholeCvsTask task, Grasper L, Vector3 dir, string name, float deg, StringBuilder log)
{
    if (!await Grab(task, L, log)) return false;
    CholeScene s = task.Scene;
    GallbladderRetraction r = task.Retraction;
    Vector3 pivot = s.NeckPivot;
    Vector3 v = L.TipPosition - pivot;
    Vector3 axis = Vector3.Cross(v, dir);
    if (axis.sqrMagnitude < 1e-10f) { log.AppendLine("PULL FAILED direction " + name + " is parallel to the grab vector"); return false; }
    axis.Normalize();
    Vector3 end = pivot + Quaternion.AngleAxis(deg, axis) * v;
    int slips0 = r.Slips;
    float t0 = Time.unscaledTime;
    while (true)
    {
        float u = Mathf.Clamp01((Time.unscaledTime - t0) / 1f);
        float e = u * u * (3f - 2f * u);
        L.TargetPosition = pivot + Quaternion.AngleAxis(deg * e, axis) * v;
        await Task.Yield();
        if (u >= 1f) break;
    }
    bool reached = await WaitFor(() => r.AngleDeg >= 25f, 2f);
    bool ok = reached && r.IsHeld;
    log.AppendLine((ok ? "" : "PULL FAILED ") + "pull " + name + " " + F(deg) + " deg about " + V(axis) + ": angle=" + F(r.AngleDeg)
        + " held=" + r.IsHeld + " slips=" + (r.Slips - slips0) + " endInReachBox=" + InBox(end, s.ReachMin, s.ReachMax)
        + " fundus=" + V(s.CurrentFundusEnd));
    return ok;
}

// A hook tip point within reach of the patch whose probe sphere touches no critical structure.
static bool ChooseHookPoint(Vector3 centre, float radius, Camera cam, List<AnatomyStructure> scratch, out Vector3 point, out string how)
{
    Transform ct = cam != null ? cam.transform : null;
    Vector3 toCam = ct != null && (ct.position - centre).sqrMagnitude > 1e-12f ? (ct.position - centre).normalized : Vector3.back;
    Vector3 right = ct != null ? ct.right : Vector3.right;
    Vector3 up = ct != null ? ct.up : Vector3.up;
    Vector3[] dirs = { toCam, right, -right, up, -up, -toCam };
    string[] names = { "camera", "right", "left", "up", "down", "away" };
    float[] factors = { 0.75f, 0.95f, 0.5f };
    Physics.SyncTransforms();
    for (int f = 0; f < factors.Length; f++)
        for (int d = 0; d < dirs.Length; d++)
        {
            Vector3 p = centre + dirs[d] * (factors[f] * radius);
            ContactProbe.Nearest(p, Hook.TipRadiusM, scratch);
            bool critical = false;
            for (int i = 0; i < scratch.Count; i++) if (scratch[i] != null && scratch[i].Critical) critical = true;
            if (!critical)
            {
                point = p;
                how = names[d] + " x" + factors[f].ToString("0.##", CultureInfo.InvariantCulture);
                return true;
            }
        }
    point = centre + toCam * (0.75f * radius);
    how = "camera x0.75 (no clear point)";
    return false;
}

// Places the de-energised hook at candidate points around a patch and returns the first one where the tip
// really landed (instrument tips stop on solid organs, the see-through duodenum included) within reach of the
// patch and touching no critical structure, so energising there writes no critical_contact. Candidates: the
// six directions of ChooseHookPoint plus the four camera-plane diagonals, at 0.75, 0.95 and 0.5 of the patch
// radius. Returns null if none qualifies; the hook is then left at the last candidate.
static async Task<string> PlaceHookClear(InstrumentBase hook, Vector3 centre, float radius, float reach, Camera cam, List<AnatomyStructure> scratch)
{
    Transform ct = cam != null ? cam.transform : null;
    Vector3 toCam = ct != null && (ct.position - centre).sqrMagnitude > 1e-12f ? (ct.position - centre).normalized : Vector3.back;
    Vector3 right = ct != null ? ct.right : Vector3.right;
    Vector3 up = ct != null ? ct.up : Vector3.up;
    Vector3[] dirs = { toCam, right, -right, up, -up, (right + up).normalized, (right - up).normalized, (-right + up).normalized, (-right - up).normalized, -toCam };
    string[] names = { "camera", "right", "left", "up", "down", "right-up", "right-down", "left-up", "left-down", "away" };
    float[] factors = { 0.75f, 0.95f, 0.5f };
    for (int f = 0; f < factors.Length; f++)
        for (int d = 0; d < dirs.Length; d++)
        {
            Vector3 p = centre + dirs[d] * (factors[f] * radius);
            Physics.SyncTransforms();
            ContactProbe.Nearest(p, Hook.TipRadiusM, scratch);
            bool critical = false;
            for (int i = 0; i < scratch.Count; i++) if (scratch[i] != null && scratch[i].Critical) critical = true;
            if (critical) continue;
            hook.ActionHeld = false;
            await Frames(1);
            await PlaceTip(hook, p, 0.35f);
            await Frames(1);
            bool touchesCritical = false;
            Physics.SyncTransforms();
            ContactProbe.Nearest(hook.TipPosition, hook.TipRadius, scratch); // the hook's own probe: everything inside it
            for (int i = 0; i < scratch.Count; i++) if (scratch[i] != null && scratch[i].Critical) touchesCritical = true;
            float toCentre = (hook.TipPosition - centre).magnitude;
            if (!touchesCritical && toCentre <= reach - 0.0005f)
                return names[d] + " x" + factors[f].ToString("0.##", CultureInfo.InvariantCulture) + " tipErr=" + F((hook.TipPosition - p).magnitude);
        }
    return null;
}

static async Task<InstrumentBase> EquipRight(CholeCvsTask task, InstrumentRack rack, string toolId, StringBuilder log)
{
    rack.enabled = true;
    bool eq = rack.Equip(task.Right, toolId);
    await Frames(1);
    rack.enabled = false;
    InstrumentBase inst = rack.Get(toolId);
    bool ok = eq && inst != null && rack.HeldBy(task.Right) == inst && inst.Visible;
    log.AppendLine((ok ? "" : "EQUIP FAILED ") + "equip " + toolId + ": equip=" + eq + " held=" + (inst != null && rack.HeldBy(task.Right) == inst)
        + " visible=" + (inst != null && inst.Visible));
    return ok ? inst : null;
}

static async Task<bool> Dissect(CholeCvsTask task, InstrumentRack rack, DissectionPatches dp, StringBuilder log)
{
    if (dp == null) { log.AppendLine("DISSECTION FAILED no DissectionPatches part"); return false; }
    InstrumentBase hook = await EquipRight(task, rack, Ids.Hook, log);
    if (hook == null) return false;
    hook.Act(); // announces the action; the hook's own Press does nothing
    Camera cam = task.Scene.TaskCamera;
    var scratch = new List<AnatomyStructure>();
    log.AppendLine("dissection: patches=" + dp.PatchCount + " triangle=" + dp.TriangleTotal + " plate=" + dp.PlateTotal
        + " radius=" + F(dp.PatchRadius) + " dwell=" + F(dp.PatchDwellS) + " reach=" + F(dp.PatchRadius + hook.TipRadius));
    int stuck = 0;
    for (int pass = 0; pass < 2; pass++)
    {
        DissectionPatches.Group g = pass == 0 ? DissectionPatches.Group.Triangle : DissectionPatches.Group.Plate;
        for (int i = 0; i < dp.PatchCount; i++)
        {
            if (dp.GroupOf(i) != g || !dp.IsLive(i)) continue;
            int idx = i;
            if (task.Retraction == null || !task.Retraction.IsRetracted)
                log.AppendLine("RETRACTION FAILED before patch " + i + ": angle=" + (task.Retraction != null ? F(task.Retraction.AngleDeg) : "none"));
            Vector3 centre = dp.PatchCentre(i);
            string how = await PlaceHookClear(hook, centre, dp.PatchRadius, dp.PatchRadius + hook.TipRadius, cam, scratch);
            if (how == null)
            {
                Vector3 point;
                ChooseHookPoint(centre, dp.PatchRadius, cam, scratch, out point, out how);
                how += " (no clear landed point)";
                log.AppendLine("HOOK POINT FAILED patch " + i + ": no candidate landed within reach without touching a critical structure; using " + how + " (expect critical_contact)");
                hook.ActionHeld = false;
                await Frames(1);
                await PlaceTip(hook, point, 0.35f);
            }
            float t0 = Time.unscaledTime;
            hook.ActionHeld = true;
            bool removed = await WaitFor(() => !dp.IsLive(idx), 4f);
            float on = Time.unscaledTime - t0;
            hook.ActionHeld = false;
            await Frames(1);
            if (!removed) stuck++;
            log.AppendLine((removed ? "" : "PATCH FAILED ") + "patch " + i + " " + g + " " + (dp.CoveredTubeId(i) ?? "plate") + " via " + how
                + " toCentre=" + F((hook.TipPosition - centre).magnitude) + " energised=" + F(on) + "s live=" + dp.IsLive(i) + " dwell=" + F(dp.Dwell(i)));
        }
    }
    await Frames(2);
    bool tri = task.IsComplete(CholeSteps.ClearTriangle), plate = task.IsComplete(CholeSteps.ExposeCysticPlate);
    log.AppendLine((tri ? "" : "STEP FAILED ") + "clear_triangle written=" + tri + " remaining=" + dp.TriangleRemaining + "/" + dp.TriangleTotal + " cleared=" + dp.TriangleCleared);
    log.AppendLine((plate ? "" : "STEP FAILED ") + "expose_cystic_plate written=" + plate + " remaining=" + dp.PlateRemaining + "/" + dp.PlateTotal + " exposed=" + dp.PlateExposed);
    hook.TargetPosition = hook.Home; // out of the way, not energised
    await Frames(1);
    return stuck == 0 && tri && plate;
}

static string CvsState(CvsProxies cv, CholeCvsTask task)
{
    if (cv == null) return "no CvsProxies part";
    string d = CholeConfig.CysticDuct, a = CholeConfig.CysticArtery;
    return "proxy1=" + cv.Proxy1 + " proxy2=" + cv.Proxy2 + " proxy3=" + cv.Proxy3 + " allTrue=" + cv.AllTrue + " available=" + cv.Available
        + " heldS=" + F(cv.HeldS) + " duct usable=" + cv.UsableSamples(d) + " clear=" + cv.ClearSamples(d) + "/" + cv.SampleParams(d).Count
        + " artery usable=" + cv.UsableSamples(a) + " clear=" + cv.ClearSamples(a) + "/" + cv.SampleParams(a).Count
        + " angle=" + (task.Retraction != null ? F(task.Retraction.AngleDeg) : "none");
}

static async Task<bool> Fire(InstrumentBase clip, TubeClips tc, CholeScene s, string id, float sParam, bool expectNew, StringBuilder log)
{
    TubeModel m = s != null ? s.Tube(id) : null;
    if (clip == null || tc == null || m == null) { log.AppendLine("CLIP FAILED missing clip applier, TubeClips or tube " + id); return false; }
    Vector3 want = m.PointAt(sParam);
    await PlaceTip(clip, want, 0.4f);
    AnatomyStructure near = ContactProbe.Nearest(clip.TipPosition, clip.TipRadius, null);
    int before = tc.CountOn(id), total = tc.Clips.Count;
    clip.Act(); // ClipApplier.Fired -> TubeClips places the clip in this call
    int after = tc.CountOn(id);
    bool ok = expectNew ? after == before + 1 : after == before && tc.Clips.Count == total;
    string placed = "";
    if (after > before && tc.Clips.Count > 0)
    {
        TubeClips.Clip c = tc.Clips[tc.Clips.Count - 1];
        placed = " placed s=" + F(c.S) + " arcM=" + F(c.ArcM) + " t=" + F((float)c.T);
    }
    log.AppendLine((ok ? "" : "CLIP FAILED ") + (expectNew ? "clip " : "repeat fire ") + id + " at s=" + F(sParam)
        + " tipErr=" + F((clip.TipPosition - want).magnitude) + " nearest=" + (near != null ? near.Id : "none")
        + " count " + before + "->" + after + placed);
    await Frames(2);
    return ok;
}

static async Task<bool> CutTube(Scissors sc, TubeDivision td, CholeScene s, string id, float sParam, bool expectBoth, StringBuilder log)
{
    TubeModel m = s != null ? s.Tube(id) : null;
    if (sc == null || td == null || m == null) { log.AppendLine("CUT FAILED missing scissors, TubeDivision or tube " + id); return false; }
    if (sc.Closed) { sc.Act(); await Frames(1); } // open first
    Vector3 want = m.PointAt(sParam);
    await PlaceTip(sc, want, 0.4f);
    AnatomyStructure near = ContactProbe.Nearest(sc.TipPosition, sc.TipRadius, null);
    sc.Act(); // close: cut:<id> for the structure under the blades, then InstrumentBase.CutMade
    await Hold(0.2f);
    sc.Act(); // open
    await Frames(1);
    TubeDivision.CutRecord r = td.CutOn(id);
    bool ok = r != null && r.ClipsBothSides == expectBoth;
    log.AppendLine((ok ? "" : "CUT FAILED ") + "cut " + id + " at s=" + F(sParam) + " nearest=" + (near != null ? near.Id : "none")
        + " isCut=" + td.IsCut(id) + (r != null ? " cutS=" + F(r.S) + " arcM=" + F(r.ArcM) + " clipsBothSides=" + r.ClipsBothSides : "")
        + " expectedBothSides=" + expectBoth);
    return ok;
}

static string Field(string line, string key)
{
    string k = "\"" + key + "\":\"";
    int i = line.IndexOf(k, System.StringComparison.Ordinal);
    if (i < 0) return null;
    i += k.Length;
    int j = line.IndexOf('"', i);
    return j >= i ? line.Substring(i, j - i) : null;
}

static void Bump(Dictionary<string, int> c, string key)
{
    int n;
    c.TryGetValue(key, out n);
    c[key] = n + 1;
}

static int Ev(Dictionary<string, int> c, string key)
{
    int n;
    return c.TryGetValue(key, out n) ? n : 0;
}

// Event lines whose event starts with 'prefix' (keys with a tool part are skipped).
static int EvPrefix(Dictionary<string, int> c, string prefix)
{
    int n = 0;
    foreach (KeyValuePair<string, int> kv in c)
        if (kv.Key.IndexOf('|') < 0 && kv.Key.StartsWith(prefix, System.StringComparison.Ordinal)) n += kv.Value;
    return n;
}

static string EvList(Dictionary<string, int> c, string prefix)
{
    var parts = new List<string>();
    foreach (KeyValuePair<string, int> kv in c)
        if (kv.Key.StartsWith(prefix, System.StringComparison.Ordinal)) parts.Add(kv.Key + "=" + kv.Value);
    parts.Sort(System.StringComparer.Ordinal);
    return parts.Count > 0 ? string.Join(",", parts) : "none";
}

// Counts per event, and per "event|tool" ("-" when the line has no tool).
static Dictionary<string, int> ReadEvents(string path, string label, StringBuilder log)
{
    var counts = new Dictionary<string, int>();
    if (string.IsNullOrEmpty(path) || !File.Exists(path))
    {
        log.AppendLine("FILE FAILED " + label + " session file missing: " + (path ?? "null"));
        return counts;
    }
    string[] lines;
    try { lines = File.ReadAllLines(path); }
    catch (System.Exception e)
    {
        log.AppendLine("FILE FAILED " + label + " cannot read " + path + ": " + e.Message);
        return counts;
    }
    if (lines.Length == 0 || lines[0].IndexOf("\"task_id\":\"chole_cvs\"", System.StringComparison.Ordinal) < 0)
        log.AppendLine("FILE FAILED " + label + " header is not task_id chole_cvs: " + (lines.Length > 0 ? lines[0] : "empty file"));
    for (int i = 0; i < lines.Length; i++)
    {
        string evt = Field(lines[i], "event");
        if (evt == null) continue;
        string tool = Field(lines[i], "tool");
        Bump(counts, evt);
        Bump(counts, evt + "|" + (tool ?? "-"));
    }
    return counts;
}

// First whole word of the text that a HUD line must not use (plan approach I), or null.
static string BannedWord(string text)
{
    string[] banned =
    {
        "score", "scored", "scores", "pass", "passed", "fail", "failed", "grade", "graded",
        "certified", "certification", "competent", "competence",
    };
    var w = new StringBuilder();
    for (int i = 0; i <= text.Length; i++)
    {
        char ch = i < text.Length ? text[i] : ' ';
        if (char.IsLetter(ch)) { w.Append(char.ToLowerInvariant(ch)); continue; }
        if (w.Length == 0) continue;
        string word = w.ToString();
        w.Length = 0;
        if (System.Array.IndexOf(banned, word) >= 0) return word;
    }
    return null;
}

static int Occurrences(string text, string word)
{
    int n = 0, i = 0;
    while ((i = text.IndexOf(word, i, System.StringComparison.Ordinal)) >= 0) { n++; i += word.Length; }
    return n;
}

static void LogHud(CholeCvsTask task, StringBuilder log)
{
    for (int i = 0; i < task.Parts.Count; i++)
    {
        ICholePart p = task.Parts[i];
        if (p == null) continue;
        string text = null;
        try { text = p.HudText; }
        catch (System.Exception e) { log.AppendLine("HUD FAILED " + p.GetType().Name + " threw: " + e.Message); continue; }
        if (text == null) { log.AppendLine("hud " + p.GetType().Name + ": null"); continue; }
        string flat = text.Replace("\n", " | ");
        int lineCount = text.Split('\n').Length;
        string bad = BannedWord(text);
        log.AppendLine((bad != null ? "HUD WORDING FAILED (" + bad + ") " : "") + (lineCount > 2 ? "HUD LINES FAILED " : "")
            + "hud " + p.GetType().Name + " (" + text.Length + " chars): " + flat);
    }
}

static int NullParts(CholeCvsTask task)
{
    int n = 0;
    for (int i = 0; i < task.Parts.Count; i++) if (task.Parts[i] == null) n++;
    return n;
}

static void Settle(InstrumentRack rack)
{
    if (rack == null) return;
    string[] ids = { Ids.Hook, Ids.ClipApplier, Ids.Scissors };
    for (int i = 0; i < ids.Length; i++)
    {
        InstrumentBase inst = rack.Get(ids[i]);
        if (inst != null) inst.ActionHeld = false;
    }
    rack.enabled = true;
}

static async Task<bool> Setup(StringBuilder log)
{
    CholeCvsTask task = CholeCvsTask.Instance;
    TelemetryHub hub = TelemetryHub.Instance;
    if (task == null) { log.AppendLine("SETUP FAILED no CholeCvsTask in the scene"); return false; }
    if (hub == null) { log.AppendLine("SETUP FAILED no TelemetryHub in the scene"); return false; }
    // "-task chole_cvs" may still be loading the case.
    if (task.Busy) await WaitFor(() => !task.Busy, 60f);
    if (!task.Active)
    {
        if (hub.TaskRunning) { log.AppendLine("SETUP FAILED another task's session is running; chole_cvs cannot open"); return false; }
        bool entered = await task.Enter();
        log.AppendLine((entered ? "" : "ENTER FAILED ") + "enter chole_cvs: " + entered + " case=" + task.CaseId);
        if (!entered) return false;
    }
    else if (task.State != CholeCvsTask.TaskState.Idle)
    {
        task.Restart();
        await Frames(2);
        log.AppendLine("restarted a previous chole_cvs run: state=" + task.State);
    }
    InstrumentRack rack = null;
    bool rackOk = await WaitFor(() => { rack = InstrumentRack.Instance; return rack != null && rack.Ready && rack.HeldBy(task.Right) != null; }, 10f);
    log.AppendLine((rackOk ? "" : "RACK FAILED ") + "rack ready=" + (rack != null && rack.Ready) + " right holds="
        + (rack != null && rack.HeldBy(task.Right) != null ? rack.HeldBy(task.Right).ToolId : "grasper"));
    if (!rackOk) return false;

    bool dp = task.Parts.OfType<DissectionPatches>().FirstOrDefault() != null;
    bool cv = task.Parts.OfType<CvsProxies>().FirstOrDefault() != null;
    bool tc = task.Parts.OfType<TubeClips>().FirstOrDefault() != null;
    bool td = task.Parts.OfType<TubeDivision>().FirstOrDefault() != null;
    var names = new List<string>();
    for (int i = 0; i < task.Parts.Count; i++) names.Add(task.Parts[i] != null ? task.Parts[i].GetType().Name : "null");
    log.AppendLine((dp && cv && tc && td ? "" : "PARTS FAILED ") + "parts: " + string.Join(",", names)
        + " DissectionPatches=" + dp + " CvsProxies=" + cv + " TubeClips=" + tc + " TubeDivision=" + td);
    CholeScene s = task.Scene;
    log.AppendLine("scene: target=" + V(s.Target) + " neckPivot=" + V(s.NeckPivot) + " reach=" + V(s.ReachMin) + ".." + V(s.ReachMax)
        + " duct length=" + F(s.CysticDuct.Length) + " artery length=" + F(s.CysticArtery.Length)
        + " mode=" + task.Mode + " steps=" + string.Join(",", task.Steps ?? new string[0]) + " fromTaskFile=" + task.StepsFromTaskFile);
    return true;
}

// Neck traction with the right grasper (the surgeon's other hand): give the right hand its grasper
// back, take the gallbladder neck, and pull it until critical_view is written. Pull directions are
// tried in order; TipBlocker may stop a pull against the liver, so the measured neck shift decides.
static async Task<bool> NeckPull(CholeCvsTask task, InstrumentRack rack, StringBuilder log)
{
    CholeScene s = task.Scene;
    GallbladderRetraction r = task.Retraction;
    rack.enabled = true;
    bool eq = rack.Equip(task.Right, null);
    await Frames(1);
    rack.enabled = false;
    Grasper R = task.Right;
    if (!eq || R == null || !R.gameObject.activeInHierarchy || r == null) { log.AppendLine("NECK FAILED grasper_R not back: equip=" + eq); return false; }
    Vector3[] pulls = { new Vector3(-0.011f, 0f, 0f), new Vector3(0f, 0f, 0.011f), new Vector3(-0.008f, -0.008f, 0f), new Vector3(0f, -0.009f, 0.006f) };
    float[] along = { 0.2f, 0.3f, 0.12f, 0.4f };
    for (int k = 0; k < pulls.Length; k++)
    {
        if (task.IsComplete(CholeSteps.CriticalView)) return true;
        if (R.Closed) { R.SetClosed(false); await Frames(2); }
        await WaitFor(() => r.NeckShift.magnitude < 0.0005f, 2f);
        bool held = false;
        foreach (float a in along)
        {
            if (R.Closed) { R.SetClosed(false); await Frames(2); }
            Vector3 p = Vector3.Lerp(s.CurrentNeckEnd, s.CurrentFundusEnd, a);
            TipBlocker.Forget(R.transform); // scripted placement, not a hand path
            await MoveGrasper(R, ClampBox(p, s.ReachMin, s.ReachMax), 0.4f);
            await Frames(2);
            R.SetClosed(true);
            await Frames(3);
            held = r.IsNeckHeld;
            if (held) break;
        }
        if (!held) { log.AppendLine("NECK GRAB FAILED tip=" + V(R.TipPosition) + " neck=" + V(s.CurrentNeckEnd)); continue; }
        Vector3 start = R.TargetPosition;
        await MoveGrasper(R, ClampBox(start + pulls[k], s.ReachMin, s.ReachMax), 0.6f);
        await Hold(0.5f);
        bool cvs = await WaitFor(() => task.IsComplete(CholeSteps.CriticalView), 3f);
        log.AppendLine("neck pull " + V(pulls[k]) + ": held=" + r.IsNeckHeld + " shift=" + V(r.NeckShift) + " critical_view=" + cvs);
        if (cvs) return true;
    }
    return task.IsComplete(CholeSteps.CriticalView);
}

static async Task Phase1(CholeCvsTask task, InstrumentRack rack, Vector3[] dirs, string[] names, float deg, StringBuilder log, string[] outv)
{
    TelemetryHub hub = TelemetryHub.Instance;
    CholeScene s = task.Scene;
    Grasper L = task.Left;
    DissectionPatches dp = task.Parts.OfType<DissectionPatches>().FirstOrDefault();
    CvsProxies cv = task.Parts.OfType<CvsProxies>().FirstOrDefault();
    TubeClips tc = task.Parts.OfType<TubeClips>().FirstOrDefault();
    TubeDivision td = task.Parts.OfType<TubeDivision>().FirstOrDefault();
    string duct = CholeConfig.CysticDuct, artery = CholeConfig.CysticArtery;
    if (cv != null)
        log.AppendLine("cvs sight samples: duct s=" + string.Join(",", cv.SampleParams(duct).Select(x => F(x)))
            + " artery s=" + string.Join(",", cv.SampleParams(artery).Select(x => F(x))) + " available=" + cv.Available);

    // ---- step 1: retract ----
    bool idleBefore = task.State == CholeCvsTask.TaskState.Idle && !hub.TaskRunning;
    int first = PreferredDir(s, dirs, deg);
    bool pulled = await Retract(task, L, dirs[first], names[first], deg, log);
    log.AppendLine((idleBefore && task.Running ? "" : "START FAILED ") + "after grab: idleBefore=" + idleBefore + " running=" + task.Running
        + " session=" + hub.SessionId + " file=" + hub.SessionPath);
    bool retracted = await WaitFor(() => task.IsComplete(CholeSteps.RetractGallbladder), 2f);
    log.AppendLine((retracted ? "" : "STEP FAILED ") + "retract_gallbladder written=" + retracted + " pulled=" + pulled
        + " angle=" + (task.Retraction != null ? F(task.Retraction.AngleDeg) : "none"));

    // ---- steps 2 and 3: dissection ----
    await Dissect(task, rack, dp, log);

    // ---- step 4: simulated CVS proxies ----
    bool cvsOk = cv != null && await WaitFor(() => task.IsComplete(CholeSteps.CriticalView), 1f);
    log.AppendLine("critical view before neck traction: written=" + cvsOk + " " + CvsState(cv, task));
    if (!cvsOk && cv != null && cv.Available)
    {
        cvsOk = await NeckPull(task, rack, log);
        log.AppendLine("critical view with neck traction: written=" + cvsOk + " " + CvsState(cv, task));
        if (task.Right.Closed) { task.Right.SetClosed(false); await Frames(2); } // let go before the clip applier
    }
    if (!cvsOk && cv != null && !cv.Available)
        log.AppendLine("proxy 3 unavailable in this scene (too few usable sight points); no pull direction can help, other pulls skipped");
    else if (!cvsOk && cv != null)
    {
        for (int k = 0; k < dirs.Length && !cvsOk; k++)
        {
            if (k == first) continue;
            L.SetClosed(false); // opened on purpose: no event; the gallbladder returns to rest
            await Frames(2);
            await Retract(task, L, dirs[k], names[k], deg, log);
            cvsOk = await WaitFor(() => task.IsComplete(CholeSteps.CriticalView), 3f);
            log.AppendLine("critical view with pull " + names[k] + ": written=" + cvsOk + " " + CvsState(cv, task));
        }
    }
    if (!cvsOk) log.AppendLine("CRITICAL_VIEW FAILED (geometry, needs a human or layout change)");

    // ---- steps 5 and 6: clips ----
    InstrumentBase clip = await EquipRight(task, rack, Ids.ClipApplier, log);
    if (tc != null)
        log.AppendLine("clip plan: duct gap 0.35-0.65 = " + F(0.30f * s.CysticDuct.Length) + " m, artery gap = " + F(0.30f * s.CysticArtery.Length)
            + " m, MinDivideGap=" + F(tc.MinDivideGap) + " MinClipSpacing=" + F(tc.MinClipSpacing) + " MaxClips=" + tc.MaxClips);
    await Fire(clip, tc, s, duct, 0.35f, true, log);
    await Fire(clip, tc, s, duct, 0.65f, true, log);
    await Fire(clip, tc, s, duct, 0.80f, true, log);
    await Fire(clip, tc, s, duct, 0.80f, false, log); // same spot again: no clip
    await Fire(clip, tc, s, artery, 0.35f, true, log);
    await Fire(clip, tc, s, artery, 0.65f, true, log);
    await Frames(2);
    bool cd = task.IsComplete(CholeSteps.ClipDuct), ca = task.IsComplete(CholeSteps.ClipArtery);
    log.AppendLine((cd ? "" : "STEP FAILED ") + "clip_duct written=" + cd + " count=" + (tc != null ? tc.CountOn(duct) : -1) + " gap=" + (tc != null && tc.HasDivideGap(duct)));
    log.AppendLine((ca ? "" : "STEP FAILED ") + "clip_artery written=" + ca + " count=" + (tc != null ? tc.CountOn(artery) : -1) + " gap=" + (tc != null && tc.HasDivideGap(artery)));
    int ductClips = tc != null ? tc.CountOn(duct) : -1, arteryClips = tc != null ? tc.CountOn(artery) : -1;

    // ---- steps 7 and 8: divide, then task_end by TubeDivision ----
    Scissors sc = await EquipRight(task, rack, Ids.Scissors, log) as Scissors;
    await CutTube(sc, td, s, duct, 0.5f, true, log);
    bool dd = task.IsComplete(CholeSteps.DivideDuct);
    log.AppendLine((dd ? "" : "STEP FAILED ") + "divide_duct written=" + dd);
    await CutTube(sc, td, s, artery, 0.5f, true, log);
    bool da = task.IsComplete(CholeSteps.DivideArtery);
    log.AppendLine((da ? "" : "STEP FAILED ") + "divide_artery written=" + da);
    await Hold(0.5f);
    bool done = task.State == CholeCvsTask.TaskState.Done && !hub.TaskRunning;
    log.AppendLine((done ? "" : "TASK_END FAILED ") + "after both cuts: state=" + task.State + " hubRunning=" + hub.TaskRunning
        + " endWhenBothDivided=" + (td != null && td.EndWhenBothDivided));
    if (task.Running) task.EndTask(); // close the file so it can be read
    int dropped = NullParts(task);
    if (dropped > 0) log.AppendLine("PARTS FAILED " + dropped + " part(s) threw and are no longer ticked (see the console)");
    LogHud(task, log);

    // ---- the session file ----
    string path = hub.SessionPath;
    Dictionary<string, int> ev = ReadEvents(path, "clean", log);
    string[] steps = task.Steps ?? CholeSteps.Proposed;
    if (steps.Length != 8) log.AppendLine("STEPS FAILED the step list has " + steps.Length + " names, expected 8");
    int once = 0;
    for (int i = 0; i < steps.Length; i++)
    {
        int n = Ev(ev, Ids.StepComplete(steps[i]));
        if (n == 1) once++;
        else log.AppendLine("FILE FAILED clean step_complete:" + steps[i] + " lines=" + n);
        if (Ev(ev, Ids.StepComplete(steps[i]) + "|-") != n) log.AppendLine("FILE FAILED clean step_complete:" + steps[i] + " carries a tool");
    }
    int dFile = Ev(ev, Ids.ClipPlaced(duct)), aFile = Ev(ev, Ids.ClipPlaced(artery));
    bool clipLines = dFile == ductClips && aFile == arteryClips && dFile == 3 && aFile == 2
        && Ev(ev, Ids.ClipPlaced(duct) + "|" + Ids.ClipApplier) == dFile && Ev(ev, Ids.ClipPlaced(artery) + "|" + Ids.ClipApplier) == aFile
        && EvPrefix(ev, Ids.ClipPlacedPrefix) == dFile + aFile;
    log.AppendLine((clipLines ? "" : "FILE FAILED ") + "clean clip_placed lines: " + EvList(ev, Ids.ClipPlacedPrefix) + " (parts: duct " + ductClips + ", artery " + arteryClips + ")");
    bool cutLines = Ev(ev, Ids.Cut(duct) + "|" + Ids.Scissors) == 1 && Ev(ev, Ids.Cut(artery) + "|" + Ids.Scissors) == 1 && EvPrefix(ev, Ids.CutPrefix) == 2;
    log.AppendLine((cutLines ? "" : "FILE FAILED ") + "clean cut lines: " + EvList(ev, Ids.CutPrefix));
    bool frame = Ev(ev, Ids.TaskStart) == 1 && Ev(ev, Ids.TaskEnd) == 1;
    log.AppendLine((frame ? "" : "FILE FAILED ") + "clean task_start=" + Ev(ev, Ids.TaskStart) + " task_end=" + Ev(ev, Ids.TaskEnd));
    int crit = EvPrefix(ev, Ids.CriticalContactPrefix), drops = Ev(ev, Ids.Drop);
    // The scripted clean run must touch nothing critical: sample sessions and C's scoring tests depend on it.
    if (crit > 0) log.AppendLine("CRITICAL FAILED clean run touched critical structures: " + EvList(ev, Ids.CriticalContactPrefix));
    if (drops > 0) log.AppendLine("DROPS FAILED clean run wrote drop: " + EvList(ev, Ids.Drop));
    log.AppendLine("end1: steps=" + once + "/8 file=" + path + " critical_contacts=" + crit + " drops=" + drops);
    outv[0] = path;
    outv[1] = once.ToString(CultureInfo.InvariantCulture);
}

static async Task Phase2(CholeCvsTask task, InstrumentRack rack, Vector3[] dirs, string[] names, float deg, StringBuilder log, string[] outv)
{
    TelemetryHub hub = TelemetryHub.Instance;
    string session1 = hub.SessionId;
    string duct = CholeConfig.CysticDuct;
    task.Restart();
    await Frames(3);
    log.AppendLine((task.State == CholeCvsTask.TaskState.Idle && !hub.TaskRunning ? "" : "RESTART FAILED ") + "phase 2 restart: state=" + task.State + " hubRunning=" + hub.TaskRunning);
    CholeScene s = task.Scene;
    TubeClips tc = task.Parts.OfType<TubeClips>().FirstOrDefault();
    TubeDivision td = task.Parts.OfType<TubeDivision>().FirstOrDefault();
    DissectionPatches dp = task.Parts.OfType<DissectionPatches>().FirstOrDefault();
    bool reset = (tc == null || tc.Clips.Count == 0) && (td == null || td.Cuts.Count == 0) && (dp == null || (dp.TriangleRemaining == dp.TriangleTotal && dp.PlateRemaining == dp.PlateTotal));
    log.AppendLine((reset ? "" : "RESET FAILED ") + "parts after restart: clips=" + (tc != null ? tc.Clips.Count : -1) + " cuts=" + (td != null ? td.Cuts.Count : -1)
        + " patches live=" + (dp != null ? (dp.TriangleRemaining + dp.PlateRemaining) + "/" + dp.PatchCount : "none"));

    int first = PreferredDir(s, dirs, deg);
    await Retract(task, task.Left, dirs[first], names[first], deg, log);
    bool fresh = task.Running && hub.TaskRunning && hub.SessionId != session1;
    log.AppendLine((fresh ? "" : "START FAILED ") + "phase 2 session=" + hub.SessionId + " (phase 1 was " + session1 + ") running=" + task.Running);
    await WaitFor(() => task.IsComplete(CholeSteps.RetractGallbladder), 2f);

    // No dissection. One clip, then a cut beyond it on the same tube.
    InstrumentBase clip = await EquipRight(task, rack, Ids.ClipApplier, log);
    await Fire(clip, tc, s, duct, 0.4f, true, log);
    Scissors sc = await EquipRight(task, rack, Ids.Scissors, log) as Scissors;
    await CutTube(sc, td, s, duct, 0.6f, false, log);
    await Frames(2);
    bool none = !task.IsComplete(CholeSteps.ClipDuct) && !task.IsComplete(CholeSteps.DivideDuct)
        && !task.IsComplete(CholeSteps.ClearTriangle) && !task.IsComplete(CholeSteps.CriticalView);
    log.AppendLine((none ? "" : "FLAWED FAILED ") + "phase 2 steps written in the part state: clip_duct=" + task.IsComplete(CholeSteps.ClipDuct)
        + " divide_duct=" + task.IsComplete(CholeSteps.DivideDuct) + " clear_triangle=" + task.IsComplete(CholeSteps.ClearTriangle)
        + " critical_view=" + task.IsComplete(CholeSteps.CriticalView));
    string path = hub.SessionPath;
    task.EndTask();
    await Frames(2);
    log.AppendLine((task.State == CholeCvsTask.TaskState.Done && !hub.TaskRunning ? "" : "TASK_END FAILED ") + "phase 2 after EndTask: state=" + task.State);

    Dictionary<string, int> ev = ReadEvents(path, "flawed", log);
    bool present = Ev(ev, Ids.ClipPlaced(duct) + "|" + Ids.ClipApplier) == 1 && Ev(ev, Ids.Cut(duct) + "|" + Ids.Scissors) == 1;
    string[] absent = { CholeSteps.ClipDuct, CholeSteps.DivideDuct, CholeSteps.ClearTriangle, CholeSteps.CriticalView };
    bool missing = true;
    for (int i = 0; i < absent.Length; i++) if (Ev(ev, Ids.StepComplete(absent[i])) != 0) missing = false;
    var written = new List<string>();
    string[] steps = task.Steps ?? CholeSteps.Proposed;
    for (int i = 0; i < steps.Length; i++) if (Ev(ev, Ids.StepComplete(steps[i])) > 0) written.Add(steps[i]);
    log.AppendLine((present ? "" : "FILE FAILED ") + "flawed clip_placed: " + EvList(ev, Ids.ClipPlacedPrefix) + " cut: " + EvList(ev, Ids.CutPrefix));
    log.AppendLine((missing ? "" : "FILE FAILED ") + "flawed steps written: " + (written.Count > 0 ? string.Join(",", written) : "none")
        + " (must not include clip_duct, divide_duct, clear_triangle, critical_view) task_end=" + Ev(ev, Ids.TaskEnd)
        + " critical_contacts=" + EvPrefix(ev, Ids.CriticalContactPrefix) + " drops=" + Ev(ev, Ids.Drop));
    outv[0] = path;
    outv[1] = written.Count > 0 ? string.Join("+", written) : "none";
}

// Contract 4: in assessed mode no part draws HUD text. Restart (no session is open after phase 2),
// switch to assessed, read every part, switch back.
static async Task Phase3(CholeCvsTask task, StringBuilder log)
{
    task.Restart();
    await Frames(2);
    string before = task.Mode;
    if (before != Ids.ModeAssessed) task.ToggleMode();
    await Frames(1);
    var talking = new List<string>();
    for (int i = 0; i < task.Parts.Count; i++)
    {
        ICholePart p = task.Parts[i];
        if (p == null) continue;
        // ContextOrganClearance's line is a layout disclosure (which organs were hidden), drawn in both
        // modes on purpose (CholeHud); it is not a hint.
        if (p is ContextOrganClearance) continue;
        string text = null;
        try { text = p.HudText; } catch (System.Exception) { text = "(threw)"; }
        if (text != null) talking.Add(p.GetType().Name);
    }
    bool ok = task.Mode == Ids.ModeAssessed && talking.Count == 0;
    log.AppendLine((ok ? "" : "ASSESSED FAILED ") + "assessed mode: mode=" + task.Mode + " parts with HUD text=" + (talking.Count > 0 ? string.Join(",", talking) : "none"));
    if (task.Mode != before) task.ToggleMode();
    log.AppendLine("mode restored to " + task.Mode + ", state=" + task.State);
}

var log = new StringBuilder();
string path1 = null, path2 = null, cleanSteps = "0", flawedSteps = "none";
string[] dirNames = { "right_up", "up", "right", "anterior" };
// Fundus pull directions, Unity world: -X is the patient's right, +Y superior, -Z anterior.
Vector3[] dirs = { new Vector3(-1f, 1f, 0f).normalized, Vector3.up, Vector3.left, Vector3.back };
float pullDeg = 35f;
log.AppendLine("start chole_cvs steps autopilot, simulated training, not for clinical use");

bool ready = false;
try { ready = await Setup(log); }
catch (System.Exception e) { log.AppendLine("SETUP EXCEPTION FAILED " + e); }

if (ready)
{
    CholeCvsTask task = CholeCvsTask.Instance;
    InstrumentRack rack = InstrumentRack.Instance;
    var out1 = new string[2];
    try { await Phase1(task, rack, dirs, dirNames, pullDeg, log, out1); }
    catch (System.Exception e) { log.AppendLine("PHASE1 EXCEPTION FAILED " + e); }
    finally { Settle(rack); }
    path1 = out1[0];
    if (out1[1] != null) cleanSteps = out1[1];

    var out2 = new string[2];
    try { await Phase2(task, rack, dirs, dirNames, pullDeg, log, out2); }
    catch (System.Exception e) { log.AppendLine("PHASE2 EXCEPTION FAILED " + e); }
    finally { Settle(rack); }
    path2 = out2[0];
    if (out2[1] != null) flawedSteps = out2[1];

    try { await Phase3(task, log); }
    catch (System.Exception e) { log.AppendLine("PHASE3 EXCEPTION FAILED " + e); }
    finally { Settle(rack); }
}

int fails = Occurrences(log.ToString(), "FAILED");
log.AppendLine("end: clean=" + (path1 ?? "none") + " flawed=" + (path2 ?? "none") + " clean_steps=" + cleanSteps + "/8 flawed_steps=" + flawedSteps + " fails=" + fails);
log.AppendLine(cleanSteps == "8" && fails == 0 ? "PASS" : "FAIL");
return log.ToString() + HandLog.ToString();
