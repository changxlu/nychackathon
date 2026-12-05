using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SurgSim;
using SurgSim.Core;

// Play mode check (owner B): with owner A's grasper model on disk, each grasper shows that model, hides only its
// primitive renderers, and keeps its tip, colliders, jaw and tint feedback. Run it with the peg board on screen and
// no task running:
//   unity command script eval --timeout 120 --project-path <repo>/unity -- --file <repo>/unity/cs-tests/playmode/GrasperModelCheck.cs --timeout 100
// Takes about 2 s (longer only while the loader is still reading the instruments folder, at most 30 s more).
// The returned log ends with "GRASPER MODEL CHECK PASS (n checks)" or "GRASPER MODEL CHECK FAIL (k of n checks
// failed)", with the failed checks listed above it.
//
// Needs assets/instruments/grasper/grasper_closed.glb as the real file (git lfs pull) and Grasper implementing
// IToolModelHost. For grasper_L and grasper_R it asserts:
//   - ToolModelLoader attached the model through IToolModelHost: no error, slot attached, host is the grasper, not waiting;
//   - the model is the child Model_<toolId> with an identity local transform, the only ToolModel under the grasper,
//     and ModelLoaded was raised for it;
//   - the three primitive renderers (Shaft, JawUpper/Blade, JawLower/Blade) are disabled and the model draws;
//   - the board shadow disc '<toolId>_shadow' is untouched;
//   - one trigger SphereCollider of GrabRadius and a kinematic Rigidbody on the grasper, no collider under the model
//     while the built-in proxies are off;
//   - the model tip is on TipPosition; TipRadius, Position and Force are as before;
//   - the model jaws follow Jaw, show the blade tint on every frame, and turn yellow, hand colour or dimmed with
//     GrabHint and IsActive (both fields are put back afterwards).
// It changes nothing else: no jaw press, no task, no rescan, no file written.
//
// Not covered: closing the jaw with the model on (that can start a task and write a session file), the holding
// colour, going back to primitives, rescans, self-heal and instrument swaps (GrasperFallbackCheck.cs), how the model
// looks (no screenshot), colliders the contact lane may add, VR.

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

static string F(double v) { return v.ToString("0.######", CultureInfo.InvariantCulture); }
static string V(Vector3 v) { return "(" + F(v.x) + ", " + F(v.y) + ", " + F(v.z) + ")"; }
static string C(Color c) { return "(" + F(c.r) + ", " + F(c.g) + ", " + F(c.b) + ", " + F(c.a) + ")"; }
static float MaxAbs(Vector3 v) { return Mathf.Max(Mathf.Abs(v.x), Mathf.Max(Mathf.Abs(v.y), Mathf.Abs(v.z))); }

// Colours match when no channel differs by 1e-3 or more.
static bool Same(Color a, Color b)
{
    return Mathf.Abs(a.r - b.r) < 1e-3f && Mathf.Abs(a.g - b.g) < 1e-3f && Mathf.Abs(a.b - b.b) < 1e-3f && Mathf.Abs(a.a - b.a) < 1e-3f;
}

// Which tint state a colour is, by the rule in Grasper.Update.
static string StateOf(Color c, Color baseColor)
{
    if (Same(c, Color.yellow)) return "yellow, can grab";
    if (Same(c, baseColor)) return "hand colour, active";
    if (Same(c, Color.Lerp(baseColor, Color.gray, 0.6f))) return "dimmed hand colour, not active";
    return "another colour";
}

static bool SamePath(string a, string b)
{
    if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
    return System.IO.Path.GetFullPath(a).TrimEnd('/', '\\') == System.IO.Path.GetFullPath(b).TrimEnd('/', '\\');
}

static Grasper FindGrasper(string id, out int found)
{
    Grasper g = null;
    found = 0;
    foreach (Grasper each in UnityEngine.Object.FindObjectsByType<Grasper>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        if (each.ToolId == id) { if (g == null) g = each; found++; }
    return g;
}

// Colour ToolModel.SetTint gives a jaw: the first material of the first renderer under the jaw node.
static bool JawColour(ToolModel model, int jaw, out Color colour)
{
    colour = Color.clear;
    Transform node = model != null ? model.JawNode(jaw) : null;
    Renderer r = node != null ? node.GetComponentInChildren<Renderer>(true) : null;
    if (r == null || r.sharedMaterial == null) return false;
    colour = r.sharedMaterial.color;
    return true;
}

// Colour of the primitive upper blade. Grasper.Update writes it through .material, so sharedMaterial is that instance.
static bool BladeColour(Grasper g, out Color colour)
{
    colour = Color.clear;
    Transform blade = g.transform.Find("JawUpper/Blade");
    Renderer r = blade != null ? blade.GetComponent<Renderer>() : null;
    if (r == null || r.sharedMaterial == null) return false;
    colour = r.sharedMaterial.color;
    return true;
}

// Null when every model jaw shows the blade colour (read in the same frame), else what differs.
static string TintMismatch(Grasper g, ToolModel model, out Color blade)
{
    if (!BladeColour(g, out blade)) return "JawUpper/Blade has no renderer or material";
    if (model.JawCount == 0) return "the model has no jaws to tint";
    for (int j = 0; j < model.JawCount; j++)
    {
        Color jawColour;
        if (!JawColour(model, j, out jawColour)) return "model jaw " + j + " has no renderer or material";
        if (!Same(jawColour, blade)) return "model jaw '" + model.JawNode(j).name + "' is " + C(jawColour) + ", blade is " + C(blade);
    }
    return null;
}

// Every check for one grasper. Returns the model's triangle count (0 when there is no model).
static async Task<int> CheckGrasper(StringBuilder log, List<string> fails, int[] count, ToolModelLoader loader, string id, Color baseColor)
{
    log.AppendLine("== " + id);

    // ---- 1. the loader gave the model to this grasper through IToolModelHost ----
    int found;
    Grasper g = FindGrasper(id, out found);
    if (!Check(log, fails, count, id + ": exactly one Grasper has this tool ID", found == 1, found + " found")) return 0;
    Check(log, fails, count, id + ": the grasper is a scene root named " + id, g.transform.parent == null && g.name == id,
        "parent " + (g.transform.parent != null ? g.transform.parent.name : "none") + ", name " + g.name);

    ToolModelLoader.Slot slot = loader.Find(id);
    if (!Check(log, fails, count, id + ": the loader has a model on disk for it", slot != null,
        "no slot after scanning " + loader.ScannedDir + ": is assets/instruments/grasper/grasper_closed.glb there?")) return 0;
    log.AppendLine("info " + id + " model file: " + (slot.Spec != null ? slot.Spec.VisualPath : "(no spec)")
                   + (slot.Spec != null && slot.Spec.Inferred ? " (no tool.json, read by convention)" : ""));
    string error = slot.Error;
    if (error != null && error.Contains("Git LFS")) error += " -> run 'git lfs pull' in the repo, then restart Play mode";
    if (!Check(log, fails, count, id + ": the model loaded without error", slot.Error == null, error)) return 0;
    ToolModel model = slot.Model;
    if (!Check(log, fails, count, id + ": the slot holds a live model instance", model != null)) return 0;
    log.AppendLine("info " + id + " triangles: " + model.Triangles.ToString(CultureInfo.InvariantCulture) + " (owner A's frames.json: 9008)");
    if (!Check(log, fails, count, id + ": the model is attached to this grasper through IToolModelHost (slot attached, host is the grasper, not waiting)",
        slot.Attached && object.ReferenceEquals(slot.Host, g) && slot.Host is IToolModelHost && slot.Waiting == null,
        "attached=" + slot.Attached + " host=" + (slot.Host != null ? slot.Host.GetType().Name + " '" + slot.Host.name + "'" : "null")
        + " IToolModelHost=" + (slot.Host is IToolModelHost) + " waiting=" + (slot.Waiting ?? "null"))) return model.Triangles;

    // ---- 2. where the model sits ----
    Transform mt = model.transform;
    Check(log, fails, count, id + ": the model is the child Model_" + id + " of the grasper", mt.parent == g.transform && model.name == "Model_" + id,
        "parent " + (mt.parent != null ? mt.parent.name : "none") + ", name " + model.name);
    Quaternion q = mt.localRotation;
    float rotOff = Mathf.Max(Mathf.Max(Mathf.Abs(q.x), Mathf.Abs(q.y)), Mathf.Max(Mathf.Abs(q.z), Mathf.Abs(Mathf.Abs(q.w) - 1f)));
    float scaleOff = MaxAbs(mt.localScale - Vector3.one);
    Check(log, fails, count, id + ": the model has an identity local transform (within 1e-5)",
        MaxAbs(mt.localPosition) < 1e-5f && rotOff < 1e-5f && scaleOff < 1e-5f,
        "position " + V(mt.localPosition) + ", rotation off by " + F(rotOff) + ", scale " + V(mt.localScale));
    ToolModel[] models = g.GetComponentsInChildren<ToolModel>(true);
    Check(log, fails, count, id + ": the model is the only ToolModel under the grasper", models.Length == 1 && models[0] == model, models.Length + " found");
    Check(log, fails, count, id + ": ModelLoaded was raised for this model (LoadedRaised)", model.LoadedRaised);

    // ---- 3. primitives hidden, model drawn ----
    string[] primitives = { "Shaft", "JawUpper/Blade", "JawLower/Blade" };
    string notHidden = "";
    foreach (string path in primitives)
    {
        Transform part = g.transform.Find(path);
        Renderer pr = part != null ? part.GetComponent<Renderer>() : null;
        if (pr == null) notHidden += path + " missing; ";
        else if (pr.enabled) notHidden += path + " still enabled; ";
    }
    Check(log, fails, count, id + ": the three primitive renderers (Shaft, JawUpper/Blade, JawLower/Blade) exist and are disabled", notHidden.Length == 0, notHidden);
    Renderer[] modelRenderers = model.GetComponentsInChildren<Renderer>(true);
    int drawn = 0;
    foreach (Renderer mr in modelRenderers) if (mr.enabled) drawn++;
    Check(log, fails, count, id + ": the model is active and draws (" + drawn + " of " + modelRenderers.Length + " renderers enabled)",
        model.gameObject.activeSelf && drawn > 0, "active " + model.gameObject.activeSelf);

    // ---- 4. the board shadow is untouched ----
    Transform shadow = null;
    int shadows = 0;
    foreach (Transform t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        if (t.name == id + "_shadow") { if (shadow == null) shadow = t; shadows++; }
    Renderer shadowR = shadow != null ? shadow.GetComponent<Renderer>() : null;
    bool shadowWanted = g.gameObject.activeSelf && g.ShadowOnBoard;
    Check(log, fails, count, id + ": the board shadow '" + id + "_shadow' is one scene root with its renderer enabled, shown exactly when the grasper is shown and ShadowOnBoard is on",
        shadows == 1 && shadow.parent == null && shadowR != null && shadowR.enabled && shadow.gameObject.activeSelf == shadowWanted,
        shadows + " found" + (shadow != null
            ? ", parent " + (shadow.parent != null ? shadow.parent.name : "none") + ", renderer " + (shadowR != null ? (shadowR.enabled ? "enabled" : "disabled") : "missing")
              + ", active " + shadow.gameObject.activeSelf + " (expected " + shadowWanted + ")"
            : ""));

    // ---- 5. colliders and Rigidbody unchanged ----
    Collider[] own = g.GetComponents<Collider>();
    SphereCollider sphere = own.Length == 1 ? own[0] as SphereCollider : null;
    Check(log, fails, count, id + ": the grasper keeps exactly one collider, a trigger SphereCollider of GrabRadius " + F(Grasper.GrabRadius) + " m",
        sphere != null && sphere.isTrigger && Mathf.Abs(sphere.radius - Grasper.GrabRadius) < 1e-7f,
        own.Length + " collider(s)" + (sphere != null ? ", trigger " + sphere.isTrigger + ", radius " + F(sphere.radius) : ""));
    Rigidbody rb = g.GetComponent<Rigidbody>();
    Check(log, fails, count, id + ": the grasper keeps its kinematic Rigidbody", rb != null && rb.isKinematic, rb == null ? "no Rigidbody" : "isKinematic false");
    if (loader.ProxyMode == ToolProxyMode.Off)
    {
        Collider[] under = model.GetComponentsInChildren<Collider>(true);
        string names = "";
        foreach (Collider col in under) names += col.GetType().Name + " on " + col.name + "; ";
        Check(log, fails, count, id + ": no collider under the model (built-in proxies are off)", under.Length == 0, names);
    }
    else log.AppendLine("note " + id + ": built-in proxies are " + loader.ProxyMode + " (-toolProxies), so colliders under the model are expected and not checked here");

    // ---- 6. tip and telemetry ----
    Vector3 tipLocal = model.TipLocal;
    log.AppendLine("info " + id + " tip node: " + (model.TipNode != null ? model.TipNode.name : "none, the most distal mesh point"));
    Check(log, fails, count, id + ": the model tip is at the model origin (|TipLocal| < 0.1 mm)", tipLocal.magnitude < 1e-4f, "TipLocal " + V(tipLocal) + " m");
    float tipOff = (mt.TransformPoint(tipLocal) - g.TipPosition).magnitude;
    Check(log, fails, count, id + ": the model tip is on TipPosition (within 0.1 mm)", tipOff < 1e-4f, "off by " + F(tipOff) + " m");
    Vector3 here = g.transform.position;
    Check(log, fails, count, id + ": telemetry unchanged: TipPosition and Position are transform.position, TipRadius is ContactRadius, Force is null",
        g.TipPosition == here && g.Position == here && g.TipRadius == Grasper.ContactRadius && g.Force == null,
        "TipPosition off by " + F((g.TipPosition - here).magnitude) + " m, Position off by " + F((g.Position - here).magnitude)
        + " m, TipRadius " + F(g.TipRadius) + ", Force " + (g.Force.HasValue ? F(g.Force.Value) : "null"));

    // ---- 7. jaw ----
    Check(log, fails, count, id + ": the model jaws follow this grasper (JawSource) and there are two of them",
        object.ReferenceEquals(model.JawSource, g) && model.JawCount == 2,
        "JawSource " + (model.JawSource != null ? model.JawSource.ToolId : "null") + ", " + model.JawCount + " jaw(s)");
    bool shown = g.gameObject.activeInHierarchy;
    if (shown)
    {
        // A jaw in motion is set in Update and copied to the model in LateUpdate: compare it at rest.
        for (int k = 0; k < 60 && g.Jaw > 0f && g.Jaw < 1f; k++) await WaitFrames(1);
        await WaitFrames(1);
        float dj = Mathf.Abs(model.JawOpen - g.Jaw);
        Check(log, fails, count, id + ": the model jaw opening equals the grasper's Jaw (within 1e-3)", dj < 1e-3f,
            "model " + F(model.JawOpen) + ", grasper " + F(g.Jaw));
    }
    else log.AppendLine("note " + id + " is hidden (its hand holds another instrument): jaw following and tint are not checked");

    // ---- 8. the model jaws show the blade tint on every frame ----
    if (shown)
    {
        string mismatch = null;
        Color blade = Color.clear;
        for (int k = 0; k < 3; k++)
        {
            await WaitFrames(1);
            string frameMismatch = TintMismatch(g, model, out blade);
            if (frameMismatch != null && mismatch == null) mismatch = "frame " + Time.frameCount + ": " + frameMismatch;
        }
        Check(log, fails, count, id + ": on 3 frames running the model jaws show the blade tint", mismatch == null, mismatch);
        log.AppendLine("info " + id + " tint now " + C(blade) + ": " + StateOf(blade, baseColor));
    }

    // ---- 9. tint states, forced through GrabHint and IsActive and put back ----
    if (!shown || g.Held != null || g.Closed || g.HeldStructure != null)
    {
        log.AppendLine("note " + id + ": skipped tint states: grasper busy (hidden, closed or holding)");
    }
    else
    {
        bool hintBefore = g.GrabHint, activeBefore = g.IsActive;
        Color dimmed = Color.Lerp(baseColor, Color.gray, 0.6f);
        try
        {
            Color seen;
            string differs;

            g.GrabHint = true;
            await WaitFrames(2);
            differs = TintMismatch(g, model, out seen);
            Check(log, fails, count, id + ": GrabHint on: the model jaws turn yellow", differs == null && Same(seen, Color.yellow), differs ?? C(seen));
            g.GrabHint = hintBefore;

            g.IsActive = true;
            await WaitFrames(2);
            differs = TintMismatch(g, model, out seen);
            Check(log, fails, count, id + ": IsActive on: the model jaws show the hand colour " + C(baseColor) + " or yellow when a peg is in reach (got " + StateOf(seen, baseColor) + ")",
                differs == null && (Same(seen, baseColor) || Same(seen, Color.yellow)), differs ?? C(seen));

            g.IsActive = false;
            await WaitFrames(2);
            differs = TintMismatch(g, model, out seen);
            Check(log, fails, count, id + ": IsActive off: the model jaws show the dimmed hand colour " + C(dimmed) + " or yellow when a peg is in reach (got " + StateOf(seen, baseColor) + ")",
                differs == null && (Same(seen, dimmed) || Same(seen, Color.yellow)), differs ?? C(seen));
        }
        finally
        {
            g.GrabHint = hintBefore;
            g.IsActive = activeBefore;
        }
    }
    return model.Triangles;
}

// ---- script ----------------------------------------------------------------------------------------------

var log = new StringBuilder();
var fails = new List<string>();
var count = new int[1];
TelemetryHub hub = TelemetryHub.Instance;
ToolModelLoader loader = ToolModelLoader.Instance;
CaseView view = UnityEngine.Object.FindAnyObjectByType<CaseView>();
SessionPlayback pb = UnityEngine.Object.FindAnyObjectByType<SessionPlayback>();
string[] ids = { Ids.GrasperL, Ids.GrasperR };
// Hand colours given to Grasper.Init in Bootstrap.cs (lines 45-46).
Color[] bases = { new Color(0.25f, 0.60f, 0.95f), new Color(0.95f, 0.45f, 0.30f) };

// The two fields this check changes, as found, to check they are put back.
var graspers = new Grasper[ids.Length];
var hintAtStart = new bool[ids.Length];
var activeAtStart = new bool[ids.Length];
for (int i = 0; i < ids.Length; i++)
{
    int n;
    graspers[i] = FindGrasper(ids[i], out n);
    if (graspers[i] != null) { hintAtStart[i] = graspers[i].GrabHint; activeAtStart[i] = graspers[i].IsActive; }
}

if (!Application.isPlaying || hub == null)
    Check(log, fails, count, "Play mode with the bootstrapped scene (TelemetryHub)", false, "playing=" + Application.isPlaying + " hub=" + (hub != null));
else if (hub.TaskRunning)
    Check(log, fails, count, "no task is running", false, "stop the task first (session " + hub.SessionId + ")");
else if (view != null && (view.Showing || view.Busy))
    Check(log, fails, count, "the peg board is on screen, not the anatomy view", false);
else if (pb != null && pb.IsReplaying)
    Check(log, fails, count, "no replay is running", false, "stop the replay first");
else if (loader == null)
    Check(log, fails, count, "ToolModelLoader exists", false, "not installed: was Play mode started with -noBootstrap?");
else
{
    try
    {
        if (!await WaitFrames(2))
            Check(log, fails, count, "Play mode is advancing frames", false, "Time.frameCount did not change in 10 s");
        else
        {
            System.DateTime w0 = System.DateTime.UtcNow;
            while (loader.Scanning && (System.DateTime.UtcNow - w0).TotalSeconds < 30.0) await Task.Yield();
            bool ready = Check(log, fails, count, "the loader finished reading the instruments folder", !loader.Scanning, "still scanning after 30 s");
            ready &= Check(log, fails, count, "the loader read the real instruments folder (" + ToolModelLoader.InstrumentsDir + ")",
                SamePath(loader.ScannedDir, ToolModelLoader.InstrumentsDir),
                "it read " + (loader.ScannedDir ?? "nothing") + ": restart Play mode, or run ToolModelCheck.cs, which scans the real folder again at its end");
            if (ready)
            {
                // Tools are looked for about once a second: ask now, every 0.5 s, for up to 3 s.
                for (int tries = 0; tries < 6; tries++)
                {
                    bool settled = true;
                    foreach (string id in ids)
                    {
                        ToolModelLoader.Slot s = loader.Find(id);
                        if (s == null || (s.Error == null && !(s.Attached && s.Model != null))) settled = false;
                    }
                    if (settled) break;
                    loader.AttachPending();
                    await Hold(0.5f);
                }
                for (int i = 0; i < loader.Slots.Count; i++)
                {
                    ToolModelLoader.Slot s = loader.Slots[i];
                    log.AppendLine("slot " + s.ToolId + ": attached=" + s.Attached + " host=" + (s.Host != null ? s.Host.GetType().Name : "none")
                                   + " error=" + (s.Error ?? "none") + " waiting=" + (s.Waiting ?? "none"));
                }
                for (int i = 0; i < loader.Problems.Count; i++) log.AppendLine("loader problem: " + loader.Problems[i]);
                log.AppendLine("built-in proxies: " + loader.ProxyMode);

                int triangles = 0;
                for (int i = 0; i < ids.Length; i++) triangles += await CheckGrasper(log, fails, count, loader, ids[i], bases[i]);
                log.AppendLine("info triangles for both graspers: " + triangles.ToString(CultureInfo.InvariantCulture) + " (owner A's frames.json: 9008 per grasper)");
            }
        }
    }
    catch (System.Exception e)
    {
        Check(log, fails, count, "no exception", false, e.ToString());
    }

    // Put back whatever an exception may have left, then check the end state.
    bool fieldsBack = true;
    for (int i = 0; i < ids.Length; i++)
    {
        if (graspers[i] == null) continue;
        if (graspers[i].GrabHint != hintAtStart[i] || graspers[i].IsActive != activeAtStart[i]) fieldsBack = false;
        graspers[i].GrabHint = hintAtStart[i];
        graspers[i].IsActive = activeAtStart[i];
    }
    Check(log, fails, count, "at the end: GrabHint and IsActive as found, no task running", fieldsBack && !hub.TaskRunning,
        "fields back " + fieldsBack + ", task running " + hub.TaskRunning);
    string notShowing = "";
    for (int i = 0; i < ids.Length; i++)
    {
        ToolModelLoader.Slot s = loader.Find(ids[i]);
        if (s == null || !s.Attached || s.Model == null || graspers[i] == null || !object.ReferenceEquals(s.Host, graspers[i])) notShowing += ids[i] + " ";
    }
    Check(log, fails, count, "at the end: the real instruments folder is still the one read and both graspers show the model",
        SamePath(loader.ScannedDir, ToolModelLoader.InstrumentsDir) && notShowing.Length == 0,
        "read " + (loader.ScannedDir ?? "nothing") + (notShowing.Length > 0 ? "; not showing the model: " + notShowing : ""));
}

if (fails.Count > 0)
{
    log.AppendLine("failed checks:");
    foreach (string f in fails) log.AppendLine("  - " + f);
}
log.Append(fails.Count == 0 ? "GRASPER MODEL CHECK PASS (" + count[0] + " checks)" : "GRASPER MODEL CHECK FAIL (" + fails.Count + " of " + count[0] + " checks failed)");
return log.ToString();
