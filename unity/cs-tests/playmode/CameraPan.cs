// Run in Play mode with: unity command script eval --file cs-tests/playmode/CameraPan.cs
// Checks ScopeCamera (right-drag pan, right+scroll zoom, Backspace reset) on the peg board without a mouse:
// pan direction and scale, rotation never changes, zoom, limits, reset, standing aside while the anatomy
// view drives the camera, keeping the pan across that trip, re-homing when other code moves the camera,
// and the same in the chole_cvs task scene.
// Prints one "PASS name" or "FAIL name: detail" line per check, then "camera pan: passed=N failed=M".
using System.Globalization;
using SurgSim;

int passed = 0, failed = 0;
var log = new System.Text.StringBuilder();
void Check(bool ok, string name, string detail)
{
    if (ok) { passed++; log.AppendLine("PASS " + name); }
    else { failed++; log.AppendLine("FAIL " + name + ": " + detail); }
}
string V(Vector3 v) { return "(" + v.x.ToString("F4", CultureInfo.InvariantCulture) + "," + v.y.ToString("F4", CultureInfo.InvariantCulture) + "," + v.z.ToString("F4", CultureInfo.InvariantCulture) + ")"; }
async System.Threading.Tasks.Task Frames(int n) { for (int i = 0; i < n; i++) await Awaitable.NextFrameAsync(); }

Camera cam = Camera.main;
ScopeCamera scope = cam != null ? cam.GetComponent<ScopeCamera>() : null;
Check(scope != null, "scope camera on the main camera", "missing");
if (scope == null) return log.ToString() + "camera pan: passed=" + passed + " failed=" + failed;

await Frames(3);
Transform t = cam.transform;
Vector3 home = t.position;
Quaternion rot = t.rotation;
float d = scope.FocusDistance;
Check(d > 0.15f && d < 0.40f, "focus distance hits the peg board", "d=" + d);
Check(!ScopeCamera.Panning, "not panning without the right button", "Panning=true");

// Drag right by 100 px: the scene follows the cursor, so the camera moves to its left.
float mpp = 2f * d * Mathf.Tan(0.5f * cam.fieldOfView * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
scope.Pan(new Vector2(100f, 0f), 0f);
Vector3 moved = t.position - home;
Check(Vector3.Dot(moved, t.right) < 0f, "drag right moves the camera left", "moved " + V(moved));
Check(Mathf.Abs(moved.magnitude - 100f * mpp) < 1e-4f, "pan scale matches the focus depth", "moved " + moved.magnitude + " expected " + (100f * mpp));
Check(Quaternion.Angle(t.rotation, rot) < 1e-3f, "pan never turns the camera", "angle " + Quaternion.Angle(t.rotation, rot));
await Frames(2);
Check((t.position - (home + moved)).magnitude < 1e-5f, "pan holds over frames", V(t.position));

// Scroll in 3 notches.
Vector3 before = t.position;
scope.Pan(Vector2.zero, 3f);
float inward = Vector3.Dot(t.position - before, t.forward);
Check(Mathf.Abs(inward - 3f * ScopeCamera.ZoomStepFraction * d) < 1e-4f, "scroll moves the camera in", "in " + inward);

// Limits.
scope.Pan(new Vector2(1e6f, 1e6f), 1e3f);
Vector3 off = scope.Offset;
Check(Mathf.Abs(new Vector2(off.x, off.y).magnitude - ScopeCamera.MaxPanFraction * d) < 1e-4f, "pan is limited", V(off));
Check(Mathf.Abs(off.z - ScopeCamera.MaxInFraction * d) < 1e-4f, "zoom in is limited", V(off));
scope.Pan(Vector2.zero, -1e3f);
Check(Mathf.Abs(scope.Offset.z + ScopeCamera.MaxOutFraction * d) < 1e-4f, "zoom out is limited", V(scope.Offset));

// Reset.
scope.ResetView();
Check((t.position - home).magnitude < 1e-5f, "reset returns home", V(t.position - home));

// Anatomy view drives the camera: the scope stands aside and the pan survives the trip.
scope.Pan(new Vector2(60f, -40f), 0f);
Vector3 panned = t.position;
Vector3 pannedOffset = scope.Offset;
var view = Object.FindAnyObjectByType<CaseView>();
string[] cases = CaseLoader.ListCases();
if (view != null && cases.Length > 0)
{
    bool ok = await view.Show(cases[0]);
    await Frames(5);
    Check(ok, "anatomy view opens " + cases[0], "Show returned false");
    Check((scope.Offset - pannedOffset).magnitude < 1e-6f, "scope keeps its pan while the anatomy view drives", V(scope.Offset));
    Check((t.position - panned).magnitude > 1e-3f, "anatomy view owns the camera", "camera did not move");
    await view.Show(null);
    await Frames(5);
    Check((t.position - panned).magnitude < 1e-5f, "back on the peg board the pan is kept", V(t.position - panned));
    scope.ResetView();
    Check((t.position - home).magnitude < 1e-5f, "reset after the trip returns to the first home", V(t.position - home));
}
else Check(false, "anatomy view available", "no CaseView or no cases under assets/");

// Other code moves the camera: that pose becomes home.
Vector3 moveTo = home + new Vector3(0f, 0.01f, 0f);
scope.Pan(new Vector2(30f, 0f), 0f);
t.position = moveTo;
await Frames(2);
Check(scope.Offset == Vector3.zero, "owner move re-homes the scope", V(scope.Offset));
scope.Pan(new Vector2(30f, 0f), 0f);
scope.ResetView();
Check((t.position - moveTo).magnitude < 1e-5f, "reset goes to the new home", V(t.position - moveTo));
t.position = home;
await Frames(2);

// chole_cvs places its own camera on the case: the scope re-homes there and pans the same way.
CholeCvsTask chole = CholeCvsTask.Instance;
if (chole != null)
{
    bool entered = await chole.Enter();
    await Frames(5);
    Check(entered, "chole_cvs scene opens", "Enter returned false");
    Vector3 cholHome = t.position;
    float cd = scope.FocusDistance;
    Check(scope.Offset == Vector3.zero, "chole camera placement re-homes the scope", V(scope.Offset));
    Check(cd > 0.02f && cd < 0.6f, "focus distance hits the anatomy in chole_cvs", "d=" + cd);
    Quaternion cholRot = t.rotation;
    scope.Pan(new Vector2(80f, 40f), 2f);
    Check((t.position - cholHome).magnitude > 1e-4f, "pan and zoom work in chole_cvs", V(t.position - cholHome));
    Check(Quaternion.Angle(t.rotation, cholRot) < 1e-3f, "pan never turns the chole camera", "angle " + Quaternion.Angle(t.rotation, cholRot));
    await Frames(3);
    Check(scope.Offset != Vector3.zero, "chole scene does not fight the pan", V(scope.Offset));
    scope.ResetView();
    Check((t.position - cholHome).magnitude < 1e-5f, "reset in chole_cvs returns to the task camera", V(t.position - cholHome));
    chole.Leave();
    await Frames(5);
}
else Check(false, "chole_cvs task available", "CholeCvsTask.Instance is null");

return log.ToString() + "camera pan: passed=" + passed + " failed=" + failed;
