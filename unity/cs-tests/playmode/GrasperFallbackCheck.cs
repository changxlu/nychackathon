using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SurgSim;
using SurgSim.Core;

// Play mode check of the graspers' visual fallback (owner B; training only, never clinical). Run it with the
// peg board on screen, both graspers visible and no task running:
//   unity command script eval --timeout 150 --project-path <repo>/unity -- --file <repo>/unity/cs-tests/playmode/GrasperFallbackCheck.cs --timeout 130
// Takes about 10 to 20 s. The returned log ends with "GRASPER FALLBACK CHECK PASS (n checks)" or
// "GRASPER FALLBACK CHECK FAIL (k of n checks failed)" (failed checks listed above it).
//
// Console errors ON PURPOSE (not failures): ToolModelLoader logs one error per bad fixture folder,
//   "[ToolModelLoader] <fixture>/lfs/grasper/grasper_closed.glb is a Git LFS pointer, not the file. ..."
//   "[ToolModelLoader] <fixture>/notglb/grasper/grasper_closed.glb is not a binary glTF (.glb) file"
// plus whatever the real instruments folder already reports on each of its scans.
//
// Behaviour under test: Grasper implements IToolModelHost. With a model its three primitive renderers
// (Shaft, JawUpper/Blade, JawLower/Blade) are disabled; with null they are enabled again and the model is
// forgotten, never destroyed; each Update it takes its primitives back by itself when its model was destroyed
// or moved off it. Its kinematic Rigidbody, its one trigger SphereCollider (GrabRadius) and its scene-root
// shadow disc '<toolId>_shadow' never change.
//   1. Empty folder, Git LFS pointer, not a GLB: both graspers show their primitives and hold no model; the
//      slots fail with the right reason; no ModelLoaded.
//   2. The real instruments folder: one Model_<toolId> per grasper, primitives off, ModelLoaded once each.
//   3. Two rescans back to back: still one model per grasper, no parked or leaked grasper model in the scene.
//   4. grasper_L's model destroyed by hand: its primitives are back 2 frames later with no loader call (the
//      loader's poll is paused for those frames), then AttachPending gives it a new instance.
//   5. grasper_R swapped for the scissors and back (InstrumentRack): the same model instance stays on it, no
//      new ModelLoaded, telemetry tool order unchanged. Skipped, with a note, when the swap cannot run safely.
// At the end the real folder is scanned again if needed, so both graspers show the model, and the fixture
// folder (env SURGSIM_GRASPER_FALLBACK, else <temp>/surgsim_grasper_fallback) is deleted.
//
// Never calls SetClosed, ToggleJaw, Act or Press: they raise ActionStarted, which can start a task and write
// a session file. Writes only inside the fixture folder.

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

// ---- what a grasper shows ----------------------------------------------------------------------------------

// How many of the three primitive renderers are enabled, or -1 when one is missing.
static int PrimitivesOn(Grasper g, out string detail)
{
    string[] paths = { "Shaft", "JawUpper/Blade", "JawLower/Blade" };
    int on = 0;
    bool missing = false;
    var sb = new StringBuilder();
    for (int i = 0; i < paths.Length; i++)
    {
        Transform t = g.transform.Find(paths[i]);
        Renderer r = t != null ? t.GetComponent<Renderer>() : null;
        sb.Append(i > 0 ? " " : "").Append(paths[i]).Append('=').Append(r == null ? "missing" : (r.enabled ? "on" : "off"));
        if (r == null) missing = true;
        else if (r.enabled) on++;
    }
    detail = sb.ToString();
    return missing ? -1 : on;
}

static string Models(ToolModel[] models)
{
    if (models.Length == 0) return "no ToolModel";
    var sb = new StringBuilder();
    for (int i = 0; i < models.Length; i++)
    {
        ToolModel m = models[i];
        sb.Append(i > 0 ? ", " : "").Append(m.name).Append(" (tool ").Append(m.ToolId ?? "null")
          .Append(", parent ").Append(m.transform.parent != null ? m.transform.parent.name : "none")
          .Append(", active ").Append(m.gameObject.activeSelf).Append(')');
    }
    return sb.ToString();
}

// The grasper's own physics, which a model must never change. Children (a model's proxies) are not read.
static string RootPhysics(Grasper g)
{
    var sb = new StringBuilder();
    Rigidbody rb = g.GetComponent<Rigidbody>();
    sb.Append(rb == null ? "no Rigidbody" : "Rigidbody kinematic=" + rb.isKinematic + " gravity=" + rb.useGravity);
    foreach (Collider c in g.GetComponents<Collider>())
    {
        sb.Append("; ").Append(c.GetType().Name).Append(" trigger=").Append(c.isTrigger).Append(" enabled=").Append(c.enabled);
        var sphere = c as SphereCollider;
        if (sphere != null) sb.Append(" radius=").Append(sphere.radius.ToString("R", CultureInfo.InvariantCulture));
    }
    return sb.ToString();
}

// As Grasper.Init builds it: kinematic Rigidbody and exactly one trigger SphereCollider of radius GrabRadius.
static bool PhysicsAsBuilt(Grasper g)
{
    Rigidbody rb = g.GetComponent<Rigidbody>();
    Collider[] cols = g.GetComponents<Collider>();
    var sphere = cols.Length == 1 ? cols[0] as SphereCollider : null;
    return rb != null && rb.isKinematic && sphere != null && sphere.isTrigger && sphere.enabled && sphere.radius == Grasper.GrabRadius;
}

// The depth-cue disc: a scene root named '<toolId>_shadow', found even while inactive.
static Renderer Shadow(Grasper g)
{
    string shadowName = g.ToolId + "_shadow";
    foreach (Transform t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        if (t.parent == null && t.name == shadowName) return t.GetComponent<Renderer>();
    return null;
}

static string SlotState(ToolModelLoader.Slot s)
{
    if (s == null) return "no slot";
    return s.ToolId + " attached=" + s.Attached + " model=" + (s.Model != null ? s.Model.name : "none")
        + " host=" + (s.Host != null ? s.Host.GetType().Name : "none") + " error=" + (s.Error ?? "none") + " waiting=" + (s.Waiting ?? "none");
}

static string Problems(ToolModelLoader loader)
{
    if (loader.Problems.Count == 0) return "none";
    var sb = new StringBuilder();
    for (int i = 0; i < loader.Problems.Count; i++) sb.Append(i > 0 ? " | " : "").Append(loader.Problems[i]);
    return sb.ToString();
}

static bool BothAttached(ToolModelLoader loader)
{
    ToolModelLoader.Slot l = loader.Find(Ids.GrasperL), r = loader.Find(Ids.GrasperR);
    return l != null && l.Attached && l.Model != null && r != null && r.Attached && r.Model != null;
}

// Calls AttachPending now and every 0.5 s until done() or the time is up.
static async Task<bool> AttachUntil(ToolModelLoader loader, float seconds, System.Func<bool> done)
{
    float t0 = Time.unscaledTime;
    System.DateTime w0 = System.DateTime.UtcNow;
    while (true)
    {
        loader.AttachPending();
        if (done()) return true;
        if (Time.unscaledTime - t0 >= seconds || (System.DateTime.UtcNow - w0).TotalSeconds > seconds + 10.0) return false;
        await Hold(0.5f);
    }
}

static int Loaded(Dictionary<string, int> loaded, string id) { int n; return loaded.TryGetValue(id, out n) ? n : 0; }

static int LoadedTotal(Dictionary<string, int> loaded)
{
    int n = 0;
    foreach (int v in loaded.Values) n += v;
    return n;
}

static int GrasperModelsInScene(out string detail)
{
    var list = new List<ToolModel>();
    foreach (ToolModel m in UnityEngine.Object.FindObjectsByType<ToolModel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        if (m.ToolId == Ids.GrasperL || m.ToolId == Ids.GrasperR) list.Add(m);
    detail = Models(list.ToArray());
    return list.Count;
}

// TelemetryHub has no public view of its registered tools; read its private list, as PlaybackCheck does.
static string HubOrder(TelemetryHub hub)
{
    System.Reflection.FieldInfo field = typeof(TelemetryHub).GetField("_tools", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    var tools = field != null ? field.GetValue(hub) as IEnumerable<ITelemetryTool> : null;
    if (tools == null) return null;
    var sb = new StringBuilder();
    foreach (ITelemetryTool t in tools) sb.Append(sb.Length > 0 ? "," : "").Append(t != null ? t.ToolId : "null");
    return sb.Length > 0 ? sb.ToString() : "(none)";
}

// ---- checks of one grasper ---------------------------------------------------------------------------------

static void CheckUnchanged(StringBuilder log, List<string> fails, int[] count, string when, Grasper g, string physicsAtStart)
{
    string physics = RootPhysics(g);
    Check(log, fails, count, when + ": " + g.ToolId + " root Rigidbody and colliders unchanged", physics == physicsAtStart, physics);
    Renderer shadow = Shadow(g);
    Check(log, fails, count, when + ": " + g.ToolId + " shadow disc '" + g.ToolId + "_shadow' is a scene root with its renderer enabled",
        shadow != null && shadow.enabled, shadow == null ? "not found" : "enabled=" + shadow.enabled);
}

// Primitives on, no model under the grasper.
static void CheckPrimitives(StringBuilder log, List<string> fails, int[] count, string when, Grasper g, string physicsAtStart)
{
    string parts;
    int on = PrimitivesOn(g, out parts);
    Check(log, fails, count, when + ": " + g.ToolId + " shows its 3 primitive renderers", on == 3, parts);
    ToolModel[] models = g.GetComponentsInChildren<ToolModel>(true);
    Check(log, fails, count, when + ": " + g.ToolId + " has no ToolModel under it", models.Length == 0, Models(models));
    CheckUnchanged(log, fails, count, when, g, physicsAtStart);
}

// A's model on, primitives off. Returns the model when it is placed as expected, else null.
static ToolModel CheckModel(StringBuilder log, List<string> fails, int[] count, string when, Grasper g, ToolModelLoader loader, string physicsAtStart)
{
    string parts;
    int on = PrimitivesOn(g, out parts);
    Check(log, fails, count, when + ": " + g.ToolId + " hides its 3 primitive renderers", on == 0, parts);
    ToolModel[] models = g.GetComponentsInChildren<ToolModel>(true);
    ToolModel m = models.Length == 1 ? models[0] : null;
    bool placed = m != null && m.name == "Model_" + g.ToolId && m.ToolId == g.ToolId && m.transform.parent == g.transform
        && m.gameObject.activeSelf && m.transform.localPosition == Vector3.zero && m.transform.localRotation == Quaternion.identity;
    Check(log, fails, count, when + ": " + g.ToolId + " has exactly one ToolModel, Model_" + g.ToolId + ", active, identity under the grasper", placed, Models(models));
    ToolModelLoader.Slot slot = loader.Find(g.ToolId);
    Check(log, fails, count, when + ": " + g.ToolId + " slot is attached to this grasper, through IToolModelHost, with that model",
        slot != null && slot.Attached && m != null && object.ReferenceEquals(slot.Model, m) && object.ReferenceEquals(slot.Host, g) && slot.Host is IToolModelHost,
        SlotState(slot));
    CheckUnchanged(log, fails, count, when, g, physicsAtStart);
    return placed ? m : null;
}

// ---- fixture -----------------------------------------------------------------------------------------------

static bool IsBinaryGltf(string path)
{
    if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
    var head = new byte[4];
    int n;
    using (FileStream fs = File.OpenRead(path)) n = fs.Read(head, 0, head.Length);
    return n == 4 && head[0] == (byte)'g' && head[1] == (byte)'l' && head[2] == (byte)'T' && head[3] == (byte)'F';
}

// The fixture root is deleted at the end, so it must not hold anything this check did not make.
static bool FixtureRootUsable(string root, out string detail)
{
    detail = root;
    if (string.IsNullOrEmpty(root)) { detail = "no fixture folder"; return false; }
    string full = Path.GetFullPath(root);
    if (full == Path.GetPathRoot(full)) { detail = root + " is a drive root"; return false; }
    if (File.Exists(full)) { detail = root + " is a file"; return false; }
    if (!Directory.Exists(full)) return true;
    if (Directory.GetFiles(full).Length > 0) { detail = root + " holds files"; return false; }
    foreach (string d in Directory.GetDirectories(full))
    {
        string n = Path.GetFileName(d);
        if (n != "empty" && n != "lfs" && n != "notglb") { detail = root + " holds '" + n + "'"; return false; }
    }
    return true;
}

// Deletes only this check's three folders, then the root if that left it empty.
static void DeleteFixture(string root)
{
    if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
    string[] names = { "empty", "lfs", "notglb" };
    foreach (string n in names)
    {
        string d = Path.Combine(root, n);
        if (Directory.Exists(d)) Directory.Delete(d, true);
    }
    if (Directory.GetFileSystemEntries(root).Length == 0) Directory.Delete(root, false);
}

static void MakeFixture(string root)
{
    DeleteFixture(root); // left over from an earlier run
    Directory.CreateDirectory(Path.Combine(root, "empty"));
    string lfs = Path.Combine(Path.Combine(root, "lfs"), "grasper");
    string notGlb = Path.Combine(Path.Combine(root, "notglb"), "grasper");
    Directory.CreateDirectory(lfs);
    Directory.CreateDirectory(notGlb);
    File.WriteAllText(Path.Combine(lfs, "grasper_closed.glb"),
        "version https://git-lfs.github.com/spec/v1\noid sha256:" + new string('0', 64) + "\nsize 195484\n", new UTF8Encoding(false));
    File.WriteAllBytes(Path.Combine(notGlb, "grasper_closed.glb"), Encoding.ASCII.GetBytes("not a glb, test file"));
}

// ---- script ------------------------------------------------------------------------------------------------

var log = new StringBuilder();
var fails = new List<string>();
var count = new int[1];
ToolModelLoader loader = ToolModelLoader.Instance;
TelemetryHub hub = TelemetryHub.Instance;
InstrumentRack rack = InstrumentRack.Instance;
Grasper gL = null, gR = null;
foreach (Grasper found in UnityEngine.Object.FindObjectsByType<Grasper>(FindObjectsInactive.Include, FindObjectsSortMode.None))
{
    if (found.ToolId == Ids.GrasperL) gL = found;
    else if (found.ToolId == Ids.GrasperR) gR = found;
}
SessionPlayback pb = UnityEngine.Object.FindAnyObjectByType<SessionPlayback>();
CaseView view = UnityEngine.Object.FindAnyObjectByType<CaseView>();
string realDir = ToolModelLoader.InstrumentsDir;
string realGlb = realDir != null ? Path.Combine(Path.Combine(realDir, "grasper"), "grasper_closed.glb") : null;
string fixture = System.Environment.GetEnvironmentVariable("SURGSIM_GRASPER_FALLBACK");
if (string.IsNullOrEmpty(fixture)) fixture = Path.Combine(Path.GetTempPath(), "surgsim_grasper_fallback");
string fixtureWhy = null;

if (!Application.isPlaying || loader == null || hub == null)
    Check(log, fails, count, "Play mode with the bootstrapped scene (ToolModelLoader, TelemetryHub)", false,
        "playing=" + Application.isPlaying + " loader=" + (loader != null) + " hub=" + (hub != null));
else if (hub.TaskRunning)
    Check(log, fails, count, "no live task is running (this check will not abort one)", false, "session " + hub.SessionId);
else if (gL == null || gR == null)
    Check(log, fails, count, "both graspers found by ToolId", false, "grasper_L=" + (gL != null) + " grasper_R=" + (gR != null));
else if ((pb != null && pb.IsReplaying) || (view != null && (view.Showing || view.Busy)) || !gL.gameObject.activeInHierarchy || !gR.gameObject.activeInHierarchy)
    Check(log, fails, count, "the peg board is on screen with both graspers visible (no replay, no anatomy view, no instrument in hand)", false,
        "replaying=" + (pb != null && pb.IsReplaying) + " anatomy=" + (view != null && (view.Showing || view.Busy))
        + " grasper_L visible=" + gL.gameObject.activeInHierarchy + " grasper_R visible=" + gR.gameObject.activeInHierarchy);
else if (!IsBinaryGltf(realGlb))
    Check(log, fails, count, "A's grasper model is on disk as a binary glTF (run 'git lfs pull' if it is a pointer)", false, realGlb ?? "(no instruments folder)");
else if (!FixtureRootUsable(fixture, out fixtureWhy))
    Check(log, fails, count, "the fixture folder is free or holds only this check's folders", false, fixtureWhy);
else
{
    string emptyDir = Path.Combine(fixture, "empty");
    string lfsDir = Path.Combine(fixture, "lfs");
    string notGlbDir = Path.Combine(fixture, "notglb");
    Grasper[] both = { gL, gR };
    var physics = new Dictionary<string, string>();
    var loaded = new Dictionary<string, int>();
    System.Action<Transform, string> onLoaded = (modelRoot, toolId) =>
    {
        string key = toolId ?? "(null)";
        loaded[key] = Loaded(loaded, key) + 1;
    };
    bool subscribed = false, swapped = false, loaderPaused = false, loaderWasEnabled = true;
    try
    {
        // ---- 0. starting point ----
        bool advancing = await WaitFrames(2);
        bool go = Check(log, fails, count, "Play mode is advancing frames", advancing, "Time.frameCount did not change in 10 s");
        System.DateTime w0 = System.DateTime.UtcNow;
        while (go && loader.Scanning && (System.DateTime.UtcNow - w0).TotalSeconds < 30.0) await Task.Yield();
        go = go && Check(log, fails, count, "ToolModelLoader is not scanning", !loader.Scanning);
        log.AppendLine("instruments folder " + realDir + ", scanned last " + loader.ScannedDir + ", fixture " + fixture);
        Check(log, fails, count, "Grasper implements IToolModelHost", typeof(IToolModelHost).IsAssignableFrom(typeof(Grasper)));
        foreach (Grasper g in both)
        {
            string parts;
            PrimitivesOn(g, out parts);
            physics[g.ToolId] = RootPhysics(g);
            log.AppendLine("     " + g.ToolId + " at start: " + parts + "; " + Models(g.GetComponentsInChildren<ToolModel>(true)) + "; " + physics[g.ToolId]);
            Check(log, fails, count, g.ToolId + " has a kinematic Rigidbody and one trigger SphereCollider of radius GrabRadius", PhysicsAsBuilt(g), physics[g.ToolId]);
        }
        ToolModelLoader.ModelLoaded += onLoaded;
        subscribed = true;
        if (go) MakeFixture(fixture);

        // ---- 1. no usable model: empty folder, Git LFS pointer, not a GLB ----
        if (go)
        {
            int loadedBefore = LoadedTotal(loaded);
            string[] dirs = { emptyDir, lfsDir, notGlbDir };
            string[] labels = { "empty folder", "Git LFS pointer", "not a GLB" };
            string[] reasons = { null, "Git LFS pointer", "not a binary glTF" };
            for (int d = 0; d < dirs.Length; d++)
            {
                log.AppendLine("== 1." + (d + 1) + " " + labels[d] + ": " + dirs[d]);
                bool clean = await loader.ScanAsync(dirs[d]);
                await WaitFrames(2); // the old models' Destroy lands at the end of a frame
                loader.AttachPending();
                await WaitFrames(2);
                log.AppendLine("     scan clean=" + clean + ", loader polling=" + loader.enabled + ", problems: " + Problems(loader));
                if (reasons[d] == null)
                {
                    Check(log, fails, count, labels[d] + ": ScanAsync returns true and there is no slot", clean && loader.Slots.Count == 0,
                        "clean=" + clean + " slots=" + loader.Slots.Count);
                }
                else
                {
                    Check(log, fails, count, labels[d] + ": ScanAsync returns false", !clean);
                    foreach (Grasper g in both)
                    {
                        ToolModelLoader.Slot s = loader.Find(g.ToolId);
                        Check(log, fails, count, labels[d] + ": slot " + g.ToolId + " failed with '" + reasons[d] + "', no model, not attached",
                            s != null && s.Error != null && s.Error.Contains(reasons[d]) && s.Model == null && !s.Attached, SlotState(s));
                    }
                }
                foreach (Grasper g in both) CheckPrimitives(log, fails, count, labels[d], g, physics[g.ToolId]);
            }
            int raised = LoadedTotal(loaded) - loadedBefore;
            Check(log, fails, count, "no ModelLoaded during step 1", raised == 0, raised + " raised");
        }

        // ---- 2. the real folder: A's model on both graspers ----
        if (go)
        {
            log.AppendLine("== 2 real instruments folder: " + realDir);
            var before = new Dictionary<string, int>(loaded);
            bool clean = await loader.ScanAsync(realDir);
            bool attached = await AttachUntil(loader, 3f, () => BothAttached(loader));
            await WaitFrames(2);
            log.AppendLine("     scan clean=" + clean + " (the real folder's own problems are not checked here), problems: " + Problems(loader));
            go = Check(log, fails, count, "real folder: both grasper slots attached within 3 s", attached && BothAttached(loader),
                SlotState(loader.Find(Ids.GrasperL)) + " | " + SlotState(loader.Find(Ids.GrasperR)));
            foreach (Grasper g in both)
            {
                CheckModel(log, fails, count, "real folder", g, loader, physics[g.ToolId]);
                int raised = Loaded(loaded, g.ToolId) - Loaded(before, g.ToolId);
                Check(log, fails, count, "real folder: ModelLoaded raised once for " + g.ToolId, raised == 1, raised + " raised");
            }
        }

        // ---- 3. two rescans back to back: no duplicate, no leak ----
        if (go)
        {
            log.AppendLine("== 3 two rescans of the real folder back to back");
            var before = new Dictionary<string, int>(loaded);
            bool first = await loader.ScanAsync(realDir);
            bool second = await loader.ScanAsync(realDir);
            bool attached = await AttachUntil(loader, 3f, () => BothAttached(loader));
            await WaitFrames(2);
            log.AppendLine("     scans clean=" + first + "," + second);
            go = Check(log, fails, count, "after two rescans: both grasper slots attached", attached && BothAttached(loader),
                SlotState(loader.Find(Ids.GrasperL)) + " | " + SlotState(loader.Find(Ids.GrasperR)));
            foreach (Grasper g in both)
            {
                CheckModel(log, fails, count, "after two rescans", g, loader, physics[g.ToolId]);
                int raised = Loaded(loaded, g.ToolId) - Loaded(before, g.ToolId);
                Check(log, fails, count, "after two rescans: ModelLoaded raised twice for " + g.ToolId + " (one new instance per scan)", raised == 2, raised + " raised");
            }
            string inScene;
            int n = GrasperModelsInScene(out inScene);
            Check(log, fails, count, "after two rescans: exactly 2 grasper ToolModels in the scene (none parked or leaked)", n == 2, inScene);
        }

        // ---- 4. self-heal: the model destroyed without telling the grasper ----
        if (go)
        {
            log.AppendLine("== 4 grasper_L's model destroyed by hand");
            ToolModelLoader.Slot slot = loader.Find(Ids.GrasperL);
            ToolModel old = slot.Model;
            ToolModel keptR = loader.Find(Ids.GrasperR).Model;
            int beforeL = Loaded(loaded, Ids.GrasperL), beforeR = Loaded(loaded, Ids.GrasperR);
            loaderWasEnabled = loader.enabled;
            loader.enabled = false; // no poll for the next frames: only the grasper itself can bring its primitives back
            loaderPaused = true;
            UnityEngine.Object.Destroy(old.gameObject);
            await WaitFrames(2);
            string parts;
            int on = PrimitivesOn(gL, out parts);
            Check(log, fails, count, "2 frames after the destroy, no loader call: grasper_L shows its 3 primitive renderers again",
                old == null && on == 3, "model destroyed=" + (old == null) + " " + parts);
            ToolModel[] left = gL.GetComponentsInChildren<ToolModel>(true);
            Check(log, fails, count, "2 frames after the destroy: grasper_L has no ToolModel under it", left.Length == 0, Models(left));
            loader.enabled = loaderWasEnabled;
            loaderPaused = false;

            bool back = await AttachUntil(loader, 4f, () => slot.Attached && slot.Model != null && !object.ReferenceEquals(slot.Model, old));
            await WaitFrames(2);
            go = Check(log, fails, count, "within 4 s of AttachPending calls the loader gives grasper_L a new model instance",
                back && slot.Attached && slot.Model != null && !object.ReferenceEquals(slot.Model, old), SlotState(slot));
            CheckModel(log, fails, count, "new instance", gL, loader, physics[Ids.GrasperL]);
            int raised = Loaded(loaded, Ids.GrasperL) - beforeL;
            Check(log, fails, count, "new instance: ModelLoaded raised once more for grasper_L", raised == 1, raised + " raised");
            ToolModelLoader.Slot slotR = loader.Find(Ids.GrasperR);
            Check(log, fails, count, "grasper_R kept the same model and saw no ModelLoaded meanwhile",
                keptR != null && slotR != null && object.ReferenceEquals(slotR.Model, keptR) && keptR.transform.parent == gR.transform && Loaded(loaded, Ids.GrasperR) == beforeR,
                SlotState(slotR));
        }

        // ---- 5. instrument swap on grasper_R ----
        if (go)
        {
            log.AppendLine("== 5 grasper_R swapped for the scissors and back");
            DesktopInput input = UnityEngine.Object.FindAnyObjectByType<DesktopInput>(FindObjectsInactive.Include);
            string skip = null;
            if (rack == null || !rack.Ready) skip = "InstrumentRack is not ready";
            else if (hub.TaskRunning) skip = "a task is running";
            else if (rack.HeldBy(gR) != null) skip = "grasper_R's hand holds an instrument";
            else if (gR.Held != null || gR.HeldStructure != null) skip = "grasper_R holds an object or tissue";
            else if (rack.Get(Ids.Scissors) == null) skip = "no scissors in the rack";
            else if (input == null || !input.isActiveAndEnabled) skip = "desktop input is off, so the rack would not show grasper_R again";
            if (skip != null) log.AppendLine("note skipped swap: " + skip);
            else
            {
                ToolModelLoader.Slot slot = loader.Find(Ids.GrasperR);
                ToolModel model = slot.Model;
                int before = Loaded(loaded, Ids.GrasperR);
                string order = HubOrder(hub);
                bool equipped = rack.Equip(gR, Ids.Scissors);
                swapped = equipped;
                Check(log, fails, count, "Equip(grasper_R, scissors) is accepted", equipped);
                await WaitFrames(2);
                Check(log, fails, count, "scissors in hand: grasper_R is hidden", !gR.gameObject.activeSelf);
                Check(log, fails, count, "scissors in hand: the same model instance stays on grasper_R and its slot stays attached",
                    model != null && object.ReferenceEquals(slot.Model, model) && model.transform.parent == gR.transform && slot.Attached,
                    SlotState(slot) + "; " + Models(gR.GetComponentsInChildren<ToolModel>(true)));
                bool returned = rack.Equip(gR, null);
                if (returned) swapped = false;
                Check(log, fails, count, "Equip(grasper_R, null) gives the grasper back", returned);
                await WaitFrames(2);
                Check(log, fails, count, "grasper back: grasper_R is visible and its hand holds no instrument", gR.gameObject.activeSelf && rack.HeldBy(gR) == null);
                ToolModel after = CheckModel(log, fails, count, "grasper back", gR, loader, physics[Ids.GrasperR]);
                Check(log, fails, count, "grasper back: it is the same model instance as before the swap", after != null && object.ReferenceEquals(after, model));
                int raised = Loaded(loaded, Ids.GrasperR) - before;
                Check(log, fails, count, "swap: no new ModelLoaded for grasper_R", raised == 0, raised + " raised");
                string orderAfter = HubOrder(hub);
                if (order == null) log.AppendLine("note TelemetryHub._tools is not readable: tool order not compared");
                else Check(log, fails, count, "swap: telemetry tools registered in the same order as before (" + order + ")", orderAfter == order, orderAfter);
            }
        }
    }
    catch (System.Exception e)
    {
        Check(log, fails, count, "no exception", false, e.ToString());
    }
    finally
    {
        // ---- 6. leave the scene as found: real models on both graspers, fixture gone ----
        if (subscribed) ToolModelLoader.ModelLoaded -= onLoaded;
        if (loaderPaused) loader.enabled = loaderWasEnabled;
        if (swapped && rack != null)
        {
            bool givenBack = rack.Equip(gR, null);
            log.AppendLine("note grasper_R was still swapped out; Equip(grasper_R, null) returned " + givenBack);
        }
        try
        {
            if (loader.ScannedDir != realDir || !BothAttached(loader))
            {
                log.AppendLine("note scanning the real instruments folder again to leave the models in place");
                await loader.ScanAsync(realDir);
                await AttachUntil(loader, 5f, () => BothAttached(loader));
            }
        }
        catch (System.Exception e)
        {
            Check(log, fails, count, "cleanup: rescan of the real folder", false, e.ToString());
        }
        try { DeleteFixture(fixture); }
        catch (System.Exception e) { Check(log, fails, count, "cleanup: fixture folder deleted", false, e.Message); }
    }

    await WaitFrames(2);
    bool showing = BothAttached(loader) && loader.ScannedDir == realDir;
    string state = "";
    foreach (Grasper g in both)
    {
        string parts;
        int on = PrimitivesOn(g, out parts);
        ToolModel[] models = g.GetComponentsInChildren<ToolModel>(true);
        ToolModelLoader.Slot s = loader.Find(g.ToolId);
        if (on != 0 || models.Length != 1 || s == null || !object.ReferenceEquals(s.Model, models[0])) showing = false;
        state += g.ToolId + ": " + parts + ", " + Models(models) + "; ";
    }
    Check(log, fails, count, "at the end: both graspers show the model, no task running", showing && !hub.TaskRunning,
        state + "scanned " + loader.ScannedDir + ", task running=" + hub.TaskRunning);
    Check(log, fails, count, "at the end: the fixture folder is gone", !Directory.Exists(fixture), fixture);
}

if (fails.Count > 0)
{
    log.AppendLine("failed checks:");
    foreach (string f in fails) log.AppendLine("  - " + f);
}
log.Append(fails.Count == 0 ? "GRASPER FALLBACK CHECK PASS (" + count[0] + " checks)" : "GRASPER FALLBACK CHECK FAIL (" + fails.Count + " of " + count[0] + " checks failed)");
return log.ToString();
