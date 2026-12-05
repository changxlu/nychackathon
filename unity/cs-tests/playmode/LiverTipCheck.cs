// Play mode check (owner B): a grasper tip pushed into the liver along the camera ray stops at the surface.
// Run in Play mode with the peg board on screen and no task running, through script eval:
//   unity command script eval --timeout 200 --project-path <repo>/unity -- --file <abs path>/LiverTipCheck.cs --timeout 180
// For case_001 and case_004: on a 5 x 5 grid over the middle of the task view, take the camera ray's first
// hit on the liver. Place grasper_R 6 mm, then 0.5 mm (closer than the 1 mm tip sphere), in front of that
// point (a scripted placement, not swept), then drive its TargetPosition 12 mm along the ray over 20
// frames, as a hand pushing in would.
// Then, as a hand pushing from the start pose would: for grasper_L, grasper_R and the hook, from home, 8 goals 15 mm inside the liver
// (seeded), driven 2 mm a frame for 90 frames, then one jump straight to the goal. Inside = the ray from
// 25 cm back along the shaft to the tip enters the liver and the ray back out from the tip does not.
// PASS for a point when the tip ends no deeper than 0.5 mm past the surface. The last line is
// "LIVER TIP CHECK PASS" or "LIVER TIP CHECK FAIL".
// Simulated training. Not for clinical use.
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SurgSim;

static async Task Frames(int n) { for (int i = 0; i < n; i++) await Task.Yield(); }

var log = new StringBuilder();
var task = CholeCvsTask.Instance;
if (task == null || task.Active) return "LIVER TIP CHECK FAIL (precondition: peg board on screen, no task running)";
string startCase = task.Config.CaseId;
int tested = 0, failed = 0;
foreach (string caseId in new[] { "case_001", "case_004" })
{
    task.Config.CaseId = caseId;
    bool entered = await task.Enter();
    for (int i = 0; i < 600 && task.Busy; i++) await Task.Yield();
    await Frames(10);
    if (!entered || !task.Active) { log.AppendLine("FAILED " + caseId + ": did not enter"); failed++; continue; }
    Grasper g = task.Right;
    Camera cam = task.Scene.TaskCamera;
    AnatomyStructure liver = task.Scene.Liver;
    var liverCols = liver.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger).ToArray();
    bool inputWas = task.DesktopInput != null && task.DesktopInput.enabled;
    if (task.DesktopInput != null) task.DesktopInput.enabled = false;
    int caseTested = 0, caseFailed = 0;
    for (int gx = 0; gx < 5; gx++)
        for (int gy = 0; gy < 5; gy++)
        {
            Ray ray = cam.ViewportPointToRay(new Vector3(0.3f + 0.1f * gx, 0.3f + 0.1f * gy, 0f));
            float best = float.PositiveInfinity;
            foreach (Collider c in liverCols)
                if (c.Raycast(ray, out RaycastHit h, 1f) && h.distance < best) best = h.distance;
            if (float.IsInfinity(best)) continue;
            // Only points where the liver is the first solid thing on the ray.
            if (Physics.Raycast(ray, out RaycastHit first, best + 0.0001f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && first.collider.GetComponentInParent<AnatomyStructure>() != liver) continue;
          foreach (float gap in new[] { 0.006f, 0.0005f })
          {
            Vector3 start = ray.GetPoint(best - gap);
            TipBlocker.Forget(g.transform);
            g.TargetPosition = start;
            await Frames(2);
            for (int k = 1; k <= 20; k++)
            {
                g.TargetPosition = ray.GetPoint(best - gap + 0.012f * k / 20f);
                await Frames(1);
            }
            await Frames(2);
            float depth = Vector3.Dot(g.TipPosition - ray.origin, ray.direction) - best;
            bool ok = depth <= 0.0005f;
            caseTested++;
            if (!ok) caseFailed++;
            if (!ok) log.AppendLine("FAILED " + caseId + " grid " + gx + "," + gy + " start " + (gap * 1000f).ToString("F1") + " mm: tip " + (depth * 1000f).ToString("F1") + " mm past the liver surface");
          }
        }
    // Push from the start pose toward goals inside the liver: tip origin (what the blocker moves).
    Bounds lb = liverCols[0].bounds;
    InstrumentRack rack = InstrumentRack.Instance;
    InstrumentBase hookTool = rack != null ? rack.Get("hook") : null;
    var pushers = new System.Collections.Generic.List<(string id, Transform tr, System.Func<Vector3> home, System.Action<Vector3> set)>
    {
        ("grasper_L", task.Left.transform, () => task.Left.Home, v => task.Left.TargetPosition = v),
        ("grasper_R", task.Right.transform, () => task.Right.Home, v => task.Right.TargetPosition = v),
    };
    if (hookTool != null && hookTool.gameObject.activeInHierarchy)
        pushers.Add(("hook", hookTool.transform, () => hookTool.Home, v => hookTool.TargetPosition = v));
    foreach (var pu in pushers)
    {
    UnityEngine.Random.InitState(7);
    for (int k = 0; k < 8; k++)
    {
        TipBlocker.Forget(pu.tr);
        pu.set(pu.home());
        await Frames(3);
        Vector3 from = pu.tr.position, goal = Vector3.zero;
        bool found = false;
        for (int tries = 0; tries < 400 && !found; tries++)
        {
            Vector3 aim = lb.center + Vector3.Scale(lb.extents, new Vector3(UnityEngine.Random.Range(-0.4f, 0.4f), UnityEngine.Random.Range(-0.4f, 0.4f), UnityEngine.Random.Range(-0.4f, 0.4f)));
            Vector3 dd = (aim - from).normalized;
            if (!liverCols[0].Raycast(new Ray(from, dd), out RaycastHit eh, 1f)) continue;
            Vector3 g2 = eh.point + dd * 0.015f;
            if (liverCols[0].Raycast(new Ray(g2, -dd), out RaycastHit _, 0.0149f)) continue; // must still be inside
            goal = g2; found = true;
        }
        if (!found) continue;
        float worst = 0f;
        for (int f = 0; f <= 90; f++)
        {
            Vector3 to = goal - pu.tr.position;
            pu.set(f < 90 ? pu.tr.position + (to.magnitude > 0.002f ? to.normalized * 0.002f : to) : goal); // last: one jump
            await Frames(f < 90 ? 1 : 3);
            Physics.SyncTransforms();
            Vector3 tipNow = pu.tr.position;
            Vector3 back = pu.tr.TransformPoint(new Vector3(0f, 0f, -0.25f));
            Vector3 d = tipNow - back; float len = d.magnitude; Vector3 dir = d / len;
            float entry = float.PositiveInfinity; bool exits = false;
            foreach (Collider c in liverCols)
            {
                if (c.Raycast(new Ray(back, dir), out RaycastHit h1, len)) entry = Mathf.Min(entry, h1.distance);
                if (c.Raycast(new Ray(tipNow, -dir), out RaycastHit _, len)) exits = true;
            }
            if (!float.IsInfinity(entry) && !exits) worst = Mathf.Max(worst, len - entry);
        }
        caseTested++;
        if (worst > 0.0005f) { caseFailed++; log.AppendLine("FAILED " + caseId + " " + pu.id + " push " + k + ": tip " + (worst * 1000f).ToString("F1") + " mm inside the liver"); }
    }
    TipBlocker.Forget(pu.tr);
    pu.set(pu.home());
    await Frames(3);
    }
    if (task.DesktopInput != null) task.DesktopInput.enabled = inputWas;
    log.AppendLine(caseId + ": " + caseTested + " points, " + caseFailed + " through the liver");
    tested += caseTested; failed += caseFailed;
    task.Leave();
    for (int i = 0; i < 600 && task.Busy; i++) await Task.Yield();
    await Frames(5);
}
task.Config.CaseId = startCase;
bool pass = failed == 0 && tested >= 10;
return log.ToString() + (pass ? "LIVER TIP CHECK PASS" : "LIVER TIP CHECK FAIL") + " (" + tested + " points, " + failed + " failed)";
