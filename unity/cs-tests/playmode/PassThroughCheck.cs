// Play mode check that solids do not pass through each other (demo-shell-spec section 7; owner B, training
// only, never clinical). Lives outside Assets, so Unity never compiles it into the project. Run it in Play
// mode with the peg board on screen and no task running:
//   unity command script eval --timeout 200 --project-path <repo>/unity -- --file <repo>/unity/cs-tests/playmode/PassThroughCheck.cs --timeout 180
// Start the editor with -sessionsDir <dir> (and -wsPort <free port> if 8765 is taken): the chole check closes
// grasper_L, which starts a practice session; it is left (aborted) at the end, never ended.
//
// Prints one "PASS name" or "FAIL name: detail" line per check, then "pass-through: passed=N failed=M".
//   peg 1  every peg keeps a solid static CapsuleCollider, radius 2 mm, height 25 mm
//   peg 2  a held ring placed into a peg is pushed out of it (PegObject.ResolveOverlaps), and after the
//          ring's LateUpdate a held ring overlaps no solid at all
//   peg 3  Recover into a slot that another ring already fills drops from one ring height higher
//   peg 4  the tip floor DesktopInput.DefaultMin.y is at least 1 mm above the board (WP5 change)
//   chole 2  neck traction toward the liver never sinks a capsule more than LiverSlackM past its rest depth,
//          and fundus retraction, which is not liver-limited (the cephalad pull goes over the rigid liver),
//          still retracts, the cephalad pull first
//   camera  zooming or panning the scope into a solid stops short of it (ScopeCamera.Unblock)
// Never writes a drop line: Recover is called with no open release, and ResetObjects raises no events.
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using SurgSim;

int passed = 0, failed = 0;
var log = new StringBuilder();
void Check(bool ok, string name, string detail)
{
    if (ok) { passed++; log.AppendLine("PASS " + name); }
    else { failed++; log.AppendLine("FAIL " + name + ": " + detail); }
}
string F(float v) { return v.ToString("F5", CultureInfo.InvariantCulture); }
string V(Vector3 v) { return "(" + F(v.x) + "," + F(v.y) + "," + F(v.z) + ")"; }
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
// Deepest penetration of any of the ring's solid boxes into collider c, meters.
float RingDepth(PegObject rg, Collider c)
{
    float best = 0f;
    foreach (BoxCollider b in rg.GetComponentsInChildren<BoxCollider>())
    {
        Vector3 dir; float dist;
        if (Physics.ComputePenetration(b, b.transform.position, b.transform.rotation, c, c.transform.position, c.transform.rotation, out dir, out dist))
            best = Mathf.Max(best, dist);
    }
    return best;
}
// Deepest penetration of the ring into any solid that is not its own, not an instrument, meters.
float RingDepthAny(PegObject rg, out string what)
{
    what = "";
    float best = 0f;
    Physics.SyncTransforms();
    foreach (BoxCollider b in rg.GetComponentsInChildren<BoxCollider>())
    {
        Vector3 half = Vector3.Scale(b.size, b.transform.lossyScale) * 0.5f;
        half = new Vector3(Mathf.Abs(half.x), Mathf.Abs(half.y), Mathf.Abs(half.z));
        foreach (Collider c in Physics.OverlapBox(b.transform.TransformPoint(b.center), half, b.transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (c.transform.IsChildOf(rg.transform) || c.GetComponentInParent<ITelemetryTool>() != null) continue;
            Vector3 dir; float dist;
            if (Physics.ComputePenetration(b, b.transform.position, b.transform.rotation, c, c.transform.position, c.transform.rotation, out dir, out dist) && dist > best)
            { best = dist; what = c.name; }
        }
    }
    return best;
}

CholeCvsTask chole = CholeCvsTask.Instance;
if (chole != null && chole.Active) { chole.Leave(); await Frames(5); }
var board = Object.FindAnyObjectByType<PegTransferSceneBuilder>();
Check(board != null && board.Objects.Count >= 2 && board.Pegs.Count > 0, "peg board present", "no board or too few objects");
if (board == null || board.Objects.Count < 2) return log.ToString() + "pass-through: passed=" + passed + " failed=" + failed;
var hub = TelemetryHub.Instance;
Check(hub == null || !hub.TaskRunning, "no task running at start", "a task is running; results may write telemetry");
board.ResetObjects();
await Frames(2);

// ---- peg 1: solid pegs ----
var pegCols = new List<CapsuleCollider>();
for (int i = 0; i < board.Pegs.Count; i++)
{
    Transform pt = board.transform.Find("Peg_" + i);
    CapsuleCollider cc = pt != null ? pt.GetComponent<CapsuleCollider>() : null;
    if (cc != null && cc.enabled && !cc.isTrigger) pegCols.Add(cc);
}
Check(pegCols.Count == board.Pegs.Count, "peg 1: every peg has a solid capsule collider", pegCols.Count + " of " + board.Pegs.Count);
if (pegCols.Count > 0)
{
    CapsuleCollider c0 = pegCols[0];
    Vector3 s = c0.transform.lossyScale;
    float r = c0.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z));
    float h = c0.height * Mathf.Abs(s.y);
    Check(Mathf.Abs(r - PegTransferSceneBuilder.PegDiameter * 0.5f) < 1e-4f && Mathf.Abs(h - PegTransferSceneBuilder.PegHeight) < 1e-4f,
          "peg 1: capsule is r 2 mm, h 25 mm", "r=" + F(r) + " h=" + F(h));
    Check(c0.attachedRigidbody == null, "peg 1: peg collider is static", "has a Rigidbody");
}

// ---- peg 2: held ring push-out ----
Grasper grasper = chole != null && chole.Left != null ? chole.Left : Object.FindAnyObjectByType<Grasper>();
PegObject ring = board.Objects[0];
Peg target = null;
foreach (Peg p in board.Pegs) if (!p.Left && p.Occupant == null) { target = p; break; }
if (grasper != null && target != null && pegCols.Count == board.Pegs.Count)
{
    ring.Grab(grasper);
    Check(ring.Holder == grasper, "peg 2: ring is held", "Holder=" + (ring.Holder != null ? ring.Holder.ToolId : "null"));
    // Ring centre 3.5 mm off the peg axis at mid-peg height: its wall cuts into the peg.
    ring.transform.position = target.Base + new Vector3(0.0035f, 0.010f, 0f);
    Physics.SyncTransforms();
    CapsuleCollider pegCol = pegCols[target.Index];
    float before = RingDepth(ring, pegCol);
    Vector3 moved = ring.ResolveOverlaps();
    float after = RingDepth(ring, pegCol);
    Check(before > 1e-4f, "peg 2: test pose overlaps the peg", "depth before=" + F(before));
    Check(after < 1e-4f, "peg 2: push-out leaves the peg", "before=" + F(before) + " after=" + F(after) + " moved=" + V(moved));
    await Frames(3);
    string what;
    float any = RingDepthAny(ring, out what);
    Check(any < 2e-4f, "peg 2: held ring overlaps no solid after LateUpdate", "depth=" + F(any) + " into " + what + " at " + V(ring.transform.position));
    board.ResetObjects(); // unparents and seats it again; raises nothing
    await Frames(2);
    Check(ring.Holder == null && ring.Seat != null, "peg 2: ring seated again after reset", "holder or seat wrong");
}
else Check(false, "peg 2: setup", "grasper=" + (grasper != null) + " freeRightPeg=" + (target != null));

// ---- peg 3: recover into an occupied slot ----
{
    PegObject a = board.Objects[0], b = board.Objects[1];
    Vector3 slot = PegTransferSceneBuilder.RecoverPosition(a.Index, board.Objects.Count);
    b.transform.position = slot; // b already fills a's slot (kinematic, off its peg for this check only)
    b.transform.rotation = Quaternion.identity;
    var arb = a.GetComponent<Rigidbody>();
    arb.isKinematic = false;
    a.transform.position = new Vector3(0.5f, -0.5f, 0.5f); // lost, with no open release: no drop event
    Physics.SyncTransforms();
    MethodInfo recover = typeof(PegObject).GetMethod("Recover", BindingFlags.NonPublic | BindingFlags.Instance);
    if (recover != null)
    {
        recover.Invoke(a, null);
        float dy = a.transform.position.y - b.transform.position.y;
        Check(dy >= PegObject.RingHeight - 1e-4f, "peg 3: recover over an occupied slot drops one ring higher", "dy=" + F(dy));
        Physics.SyncTransforms();
        string what;
        float any = RingDepthAny(a, out what);
        Check(any < 1e-4f, "peg 3: recovered ring is not inside another ring", "depth=" + F(any) + " into " + what);
    }
    else Check(false, "peg 3: PegObject.Recover found", "method missing");
    board.ResetObjects();
    await Frames(2);
}

// ---- peg 4: tip floor ----
Check(DesktopInput.DefaultMin.y >= 0.001f - 1e-6f, "peg 4: tip floor is at least 1 mm above the board", "DefaultMin.y=" + F(DesktopInput.DefaultMin.y));

// ---- camera: the scope stops short of a solid ----
Camera cam = Camera.main;
ScopeCamera scope = cam != null ? cam.GetComponent<ScopeCamera>() : null;
if (scope != null)
{
    await Frames(3);
    scope.ResetView();
    Transform t = cam.transform;
    Vector3 home = t.position;
    float d = scope.FocusDistance;
    float near = cam.nearClipPlane;
    // A 1 cm thick wall straight ahead at 30% of the focus distance (zoom alone may go to 60%).
    var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
    wall.name = "PassThroughWall";
    wall.transform.SetPositionAndRotation(home + t.forward * (0.3f * d), t.rotation);
    wall.transform.localScale = new Vector3(0.2f, 0.2f, 0.01f);
    Physics.SyncTransforms();
    scope.Pan(Vector2.zero, 1e3f);
    float ahead = Vector3.Dot(t.position - home, t.forward);
    bool inside = System.Array.Exists(Physics.OverlapSphere(t.position, near), hit => hit.gameObject == wall);
    Check(!inside && ahead < 0.3f * d - 0.005f, "camera: zoom stops short of a solid", "ahead=" + F(ahead) + " wallAt=" + F(0.3f * d - 0.005f) + " inside=" + inside);
    Check(ahead > 0.001f, "camera: zoom still moves toward the solid", "ahead=" + F(ahead));
    scope.ResetView();
    // A wall to the right: panning right stops short of it.
    wall.transform.SetPositionAndRotation(home + t.right * (0.15f * d), t.rotation * Quaternion.Euler(0f, 90f, 0f));
    Physics.SyncTransforms();
    float metersPerPixel = 2f * d * Mathf.Tan(0.5f * cam.fieldOfView * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
    scope.Pan(new Vector2(-(0.5f * d) / metersPerPixel, 0f), 0f); // drag left = camera right
    float side = Vector3.Dot(t.position - home, t.right);
    Check(side < 0.15f * d - 0.005f, "camera: pan stops short of a solid", "side=" + F(side) + " wallAt=" + F(0.15f * d - 0.005f));
    Object.Destroy(wall);
    await Frames(2);
    scope.ResetView();
    Check((t.position - home).magnitude < 1e-5f, "camera: reset returns home after the walls", V(t.position - home));
}
else Check(false, "camera: scope camera present", "no ScopeCamera on the main camera");

// ---- chole 2: gallbladder vs liver ----
if (chole != null)
{
    bool entered = await chole.Enter();
    await Frames(5);
    Check(entered, "chole 2: chole_cvs opens", "Enter returned false");
    CholeScene s = chole.Scene;
    GallbladderRetraction r = chole.Retraction;
    Grasper L = chole.Left;
    if (entered && s != null && r != null && L != null && s.Liver != null)
    {
        var liver = new List<Collider>();
        foreach (Collider c in s.Liver.GetComponentsInChildren<Collider>(true)) if (c != null && !c.isTrigger) liver.Add(c);
        var caps = s.GallbladderCapsules;
        await WaitFor(() => r.AngleDeg < 0.5f && r.NeckShift.magnitude < 1e-4f, 3f);
        Physics.SyncTransforms();
        var rest = new float[caps.Count, liver.Count];
        // Same volume depth the retraction uses: ComputePenetration against the non-convex liver mesh only
        // sees crossed triangles, so a capsule resting in the liver bed reads noise and one wholly inside reads 0.
        float Depth(CapsuleCollider cap, Collider o) { return GallbladderRetraction.LiverDepth(cap, o); }
        for (int i = 0; i < caps.Count; i++) for (int j = 0; j < liver.Count; j++) rest[i, j] = Depth(caps[i], liver[j]);
        float Excess()
        {
            Physics.SyncTransforms();
            float worst = 0f;
            for (int i = 0; i < caps.Count; i++)
                for (int j = 0; j < liver.Count; j++)
                    if (liver[j].enabled && liver[j].gameObject.activeInHierarchy) worst = Mathf.Max(worst, Depth(caps[i], liver[j]) - rest[i, j]);
            return worst;
        }
        Check(liver.Count > 0, "chole 2: liver has colliders", "none");

        Bounds lb = liver[0].bounds;
        foreach (Collider c in liver) lb.Encapsulate(c.bounds);

        // Neck traction with grasper_R (the rack gives the right hand its grasper back), driven into the liver.
        InstrumentRack rack = InstrumentRack.Instance;
        Grasper R = chole.Right;
        if (rack != null) { rack.enabled = true; rack.Equip(R, null); await Frames(1); rack.enabled = false; }
        bool neckHeld = false;
        foreach (float a in new[] { 0.2f, 0.3f, 0.12f, 0.4f })
        {
            if (R == null || !R.gameObject.activeInHierarchy) break;
            if (R.Closed) { R.SetClosed(false); await Frames(2); }
            Vector3 p = Vector3.Lerp(s.CurrentNeckEnd, s.CurrentFundusEnd, a);
            TipBlocker.Forget(R.transform);
            R.TargetPosition = new Vector3(Mathf.Clamp(p.x, s.ReachMin.x, s.ReachMax.x), Mathf.Clamp(p.y, s.ReachMin.y, s.ReachMax.y), Mathf.Clamp(p.z, s.ReachMin.z, s.ReachMax.z));
            await Frames(4);
            R.SetClosed(true); // starts the practice session
            await Frames(3);
            neckHeld = r.IsNeckHeld;
            if (neckHeld) break;
        }
        Check(neckHeld, "chole 2: grasper_R holds the gallbladder neck", "tip=" + (R != null ? V(R.TipPosition) : "none"));
        if (neckHeld)
        {
            Vector3 from = R.TipPosition, to = lb.center;
            int blocked0 = r.BlockedSteps;
            float worst = 0f;
            float t0 = Time.unscaledTime;
            while (Time.unscaledTime - t0 < 1.5f)
            {
                float u = Mathf.Clamp01((Time.unscaledTime - t0) / 1.2f);
                R.TargetPosition = Vector3.Lerp(from, to, u);
                await Task.Yield();
                worst = Mathf.Max(worst, Excess());
            }
            Check(worst <= r.LiverSlackM + 1e-4f, "chole 2: neck traction never sinks the gallbladder into the liver past its rest depth",
                  "worst extra depth=" + F(worst) + " slack=" + F(r.LiverSlackM) + " shift=" + V(r.NeckShift) + " blocked=" + (r.BlockedSteps - blocked0));
            R.SetClosed(false);
            await WaitFor(() => r.NeckShift.magnitude < 1e-4f, 3f);
        }
        if (rack != null) rack.enabled = true;

        // Grab near the fundus-end capsule.
        Vector3 c0 = caps.Count > 0 ? caps[0].bounds.center : s.CurrentFundusEnd;
        bool held = false;
        Vector3[] tries = { Vector3.zero, new Vector3(0f, 0.006f, 0f), new Vector3(0f, -0.006f, 0f), new Vector3(0f, 0f, -0.008f) };
        for (int k = 0; k < tries.Length && !held; k++)
        {
            if (L.Closed) { L.SetClosed(false); await Frames(2); }
            Vector3 p = c0 + tries[k];
            L.TargetPosition = new Vector3(Mathf.Clamp(p.x, s.ReachMin.x, s.ReachMax.x), Mathf.Clamp(p.y, s.ReachMin.y, s.ReachMax.y), Mathf.Clamp(p.z, s.ReachMin.z, s.ReachMax.z));
            await Frames(4);
            L.SetClosed(true);
            await Frames(3);
            held = r.IsHeld && L.HeldStructure == s.Gallbladder;
        }
        Check(held, "chole 2: retractor holds the gallbladder", "tip=" + V(L.TipPosition));
        if (held)
        {
            // Fundus retraction: the cephalad pull over the liver first, then other directions.
            if (L.Closed) { L.SetClosed(false); await Frames(2); }
            await WaitFor(() => r.AngleDeg < 1f, 3f);
            bool retracted = false, cephalad = false;
            int tryNo = 0;
            string tried = "";
            Vector3[] dirs = { new Vector3(-1f, 1f, 0f).normalized, Vector3.up, new Vector3(0f, 1f, -1f).normalized, Vector3.left, Vector3.right, Vector3.back };
            foreach (Vector3 dir in dirs)
            {
                if (retracted) break;
                if (L.Closed) { L.SetClosed(false); await Frames(2); }
                await WaitFor(() => r.AngleDeg < 1f, 3f);
                L.TargetPosition = caps.Count > 0 ? caps[0].bounds.center : s.CurrentFundusEnd;
                await Frames(4);
                L.SetClosed(true);
                await Frames(3);
                if (!r.IsHeld) { tried += " " + V(dir) + ":nohold"; continue; }
                Vector3 pivot = s.NeckPivot, v = L.TipPosition - pivot;
                Vector3 axis = Vector3.Cross(v, dir);
                if (axis.sqrMagnitude < 1e-10f) continue;
                axis.Normalize();
                float t1 = Time.unscaledTime;
                while (Time.unscaledTime - t1 < 1.2f)
                {
                    float u = Mathf.Clamp01((Time.unscaledTime - t1) / 1f);
                    L.TargetPosition = pivot + Quaternion.AngleAxis(40f * u, axis) * v;
                    await Task.Yield();
                }
                retracted = await WaitFor(() => r.IsRetracted, 1.5f);
                if (tryNo++ == 0) cephalad = retracted;
                tried += " " + V(dir) + ":" + F(r.AngleDeg);
            }
            Check(retracted && cephalad, "chole 2: fundus retraction retracts, the cephalad pull over the liver included", "angles" + tried);
            if (L.Closed) L.SetClosed(false);
        }
    }
    else Check(false, "chole 2: setup", "scene/retraction/grasper_L/liver missing");
    chole.Leave();
    await Frames(5);
}
else Check(false, "chole 2: chole_cvs task available", "CholeCvsTask.Instance is null");

return log.ToString() + "pass-through: passed=" + passed + " failed=" + failed;
