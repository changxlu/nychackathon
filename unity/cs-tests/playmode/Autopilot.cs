using System.Linq;
using System.Text;
using SurgSim;
using SurgSim.Overlay;
using UnityEngine.UI;

// Play mode autopilot for the peg transfer task, run by ../playtest.sh through `unity command script eval`.
// A full run: 12 transfers with a hand-off each, plus
//   - start: the task starts at the first successful grasp and by nothing else (owner B decision 4c);
//   - one mid-air release over the board: the object lands inside the reachable field, no drop line
//     is written, and it is picked up again and transferred (decision 4b);
//   - one release beyond the reachable field: the object is put back and exactly one drop line is written;
//   - push-to-talk and one quiz answer.
// A check that does not hold writes a line containing "FAILED"; playtest.sh fails on that word.
// The last line ("end: ...") is parsed by playtest.sh: keep its format.

static async Task Hold(float secs)
{
    float t0 = Time.unscaledTime;
    while (Time.unscaledTime - t0 < secs) await Task.Yield();
}

static async Task Move(Grasper g, Vector3 to, float secs)
{
    Vector3 from = g.TargetPosition;
    float t0 = Time.unscaledTime;
    while (true)
    {
        float u = Mathf.Clamp01((Time.unscaledTime - t0) / secs);
        float s = u * u * (3f - 2f * u);
        g.TargetPosition = Vector3.Lerp(from, to, s);
        if (u >= 1f) break;
        await Task.Yield();
    }
}

// Brings the open tip onto the object, ready to close. Pegs are solid for the tip (PR 201), so a
// seated ring is taken at its rim on the side toward the tool's pivot, not at its centre over the peg.
static async Task Approach(Grasper g, PegObject obj)
{
    Vector3 p = obj.transform.position;
    Vector3 side = g.Pivot - p; side.y = 0f;
    side = side.sqrMagnitude > 1e-8f ? side.normalized * RimOffset : Vector3.zero;
    await Move(g, new Vector3(p.x, 0.04f, p.z) + side, 0.35f);
    p = obj.transform.position;
    await Move(g, p + side + Vector3.up * 0.001f, 0.25f);
}

// Peg radius 2 mm + tip sphere 1 mm + skin, with margin; inside the ring's 6 mm outer radius.
const float RimOffset = 0.0045f;

static async Task<bool> Pick(Grasper g, PegObject obj, StringBuilder log)
{
    await Approach(g, obj);
    g.SetClosed(true);
    await Hold(0.15f);
    bool ok = g.Held == obj;
    if (!ok) log.AppendLine("PICK FAILED obj " + obj.Index + " by " + g.ToolId + " held=" + (g.Held != null ? g.Held.Index.ToString() : "null"));
    return ok;
}

static async Task<bool> HandOff(Grasper from, Grasper to, PegObject obj, Vector3 meet, StringBuilder log)
{
    await Move(from, meet, 0.4f);
    Vector3 p = obj.transform.position;
    await Move(to, new Vector3(p.x, p.y + 0.02f, p.z), 0.3f);
    await Move(to, obj.transform.position, 0.2f);
    to.SetClosed(true);
    await Hold(0.2f);
    bool ok = to.Held == obj && obj.Holder == to && from.Held == null && !from.Closed;
    if (!ok) log.AppendLine("HANDOFF FAILED obj " + obj.Index + " toHeld=" + (to.Held == obj) + " holder=" + (obj.Holder != null ? obj.Holder.ToolId : "null") + " fromHeld=" + (from.Held != null) + " fromClosed=" + from.Closed);
    await Move(from, from.Home, 0.3f);
    return ok;
}

static async Task<bool> Place(Grasper g, PegObject obj, Peg dest, StringBuilder log)
{
    Vector3 want = dest.Base + Vector3.up * 0.022f;
    for (int i = 0; i < 2; i++)
    {
        Vector3 offset = obj.transform.position - g.transform.position;
        await Move(g, want - offset, i == 0 ? 0.45f : 0.1f);
    }
    g.SetClosed(false);
    await Hold(0.2f);
    bool ok = obj.Seat == dest;
    if (!ok) log.AppendLine("PLACE FAILED obj " + obj.Index + " on peg " + dest.Index + " seat=" + (obj.Seat != null ? obj.Seat.Index.ToString() : "null") + " pos=" + obj.transform.position.ToString("F4"));
    await Move(g, g.Home, 0.3f);
    return ok;
}

var log = new StringBuilder();
var hub = TelemetryHub.Instance;
var task = Object.FindAnyObjectByType<PegTransferTask>();
var board = Object.FindAnyObjectByType<PegTransferSceneBuilder>();
var input = Object.FindAnyObjectByType<DesktopInput>();
var gs = Object.FindObjectsByType<Grasper>(FindObjectsSortMode.None);
Grasper L = gs.First(g => g.ToolId == "grasper_L");
Grasper R = gs.First(g => g.ToolId == "grasper_R");
var overlay = Object.FindAnyObjectByType<OverlayRenderer>();
log.AppendLine("start phase=" + task.Current + " mode=" + task.Mode + " steps=" + string.Join(",", task.Steps) + " clients=" + hub.ClientCount);

Vector3 meet = new Vector3(0f, 0.055f, 0f);
int n = 0;

// ---- transfer out: left pegs -> right pegs, picked by L, handed to R ----
foreach (PegObject obj in board.Objects.ToArray())
{
    if (n == 0)
    {
        // Decision 4c: nothing but the first successful grasp starts the task. Checked in the same
        // call that closes the jaw: idle before it; running, at t = 0, right after it.
        await Approach(L, obj);
        bool idleBefore = task.Current == PegTransferTask.Phase.Idle && !hub.TaskRunning;
        L.SetClosed(true);
        bool startedByGrasp = L.Held == obj && task.Current == PegTransferTask.Phase.TransferOut && hub.TaskRunning && hub.TaskTime <= 0.001;
        log.AppendLine((idleBefore && startedByGrasp ? "" : "START FAILED ") + "after first grasp phase=" + task.Current + " running=" + hub.TaskRunning + " session=" + hub.SessionId
            + " idleBefore=" + idleBefore + " held=" + (L.Held == obj) + " t=" + hub.TaskTime.ToString("F3"));
        await Hold(0.15f);
    }
    else await Pick(L, obj, log);
    await HandOff(L, R, obj, meet, log);

    if (n == 2)
    {
        // Decision 4b, not a drop: let go in mid-air between the peg groups. The object lands on the
        // board inside the reachable field, nothing is written, and it is picked up again.
        int dropsBefore = task.Drops, landingsBefore = task.Landings;
        await Move(R, new Vector3(0f, 0.05f, 0.01f), 0.3f);
        R.SetClosed(false);
        // 1.2 s as before, longer only if the object has not come to rest by then.
        float t0 = Time.unscaledTime;
        while ((obj.Pending || Time.unscaledTime - t0 < 1.2f) && Time.unscaledTime - t0 < 5f) await Task.Yield();
        bool landed = task.Drops == dropsBefore && task.Landings == landingsBefore + 1 && !obj.Pending && obj.Seat == null
            && PegObject.InReach(obj.transform.position);
        log.AppendLine((landed ? "" : "LANDING FAILED ") + "after mid-air release: drops=" + task.Drops + " landings=" + task.Landings
            + " airborne=" + obj.Airborne + " pending=" + obj.Pending + " pos=" + obj.transform.position.ToString("F4"));
        await Pick(R, obj, log);
    }
    if (n == 3)
    {
        // Push-to-talk while holding, through the same hub entry the overlay calls.
        hub.LogTalk(true);
        await Hold(0.8f);
        hub.LogTalk(false);
    }
    if (n == 4 && overlay != null)
    {
        // Answer the quiz card a socket client sent, by clicking its second option.
        float t0 = Time.unscaledTime;
        while (!overlay.QuizActive && Time.unscaledTime - t0 < 20f) await Task.Yield();
        log.AppendLine("quizActive=" + overlay.QuizActive + " waited=" + (Time.unscaledTime - t0).ToString("F1"));
        if (overlay.QuizActive)
        {
            await Hold(0.3f);
            Button pick = null;
            foreach (Button b in Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
            {
                foreach (Text t in b.GetComponentsInChildren<Text>()) // glass options: keycap Text comes first
                    if (t != null && t.text.Contains("common bile duct")) pick = b;
            }
            log.AppendLine("quiz button found=" + (pick != null));
            if (pick != null) pick.onClick.Invoke();
            await Hold(0.3f);
        }
    }
    if (n == 5)
    {
        // Decision 4b, the one drop of this run: let go beyond the field the tips can reach. The
        // object comes to rest on the table outside the reach box, is put back at the front edge of
        // the board, and one drop line is written. DesktopInput clamps the tip of the active tool
        // to the reachable volume. R is not the active tool unless someone pressed Tab or E; only
        // in that case DesktopInput is switched off for this one move.
        int dropsBefore = task.Drops, landingsBefore = task.Landings;
        bool unclamp = input != null && input.enabled && R.IsActive;
        if (unclamp) input.enabled = false;
        await Move(R, new Vector3(PegObject.ReachX + 0.03f, 0.03f, 0f), 0.4f);
        Vector3 releasedAt = obj.transform.position;
        R.SetClosed(false);
        float t0 = Time.unscaledTime;
        while (task.Drops == dropsBefore && Time.unscaledTime - t0 < 5f) await Task.Yield();
        await Hold(0.2f);
        if (unclamp) input.enabled = true;
        bool dropped = !PegObject.InReach(releasedAt) && task.Drops == dropsBefore + 1 && task.Landings == landingsBefore
            && !obj.Pending && obj.Seat == null && PegObject.InReach(obj.transform.position);
        log.AppendLine((dropped ? "" : "DROP FAILED ") + "after out-of-reach release: drops=" + task.Drops + " landings=" + task.Landings
            + " releasedAt=" + releasedAt.ToString("F4") + " waited=" + (Time.unscaledTime - t0).ToString("F1")
            + " pending=" + obj.Pending + " pos=" + obj.transform.position.ToString("F4"));
        await Pick(R, obj, log);
    }

    Peg dest = board.Pegs.First(p => !p.Left && p.Occupant == null);
    await Place(R, obj, dest, log);
    n++;
}
log.AppendLine("after out: phase=" + task.Current + " onRight=" + board.CountOn(false) + " drops=" + task.Drops + " landings=" + task.Landings);

// ---- transfer back: right pegs -> left pegs, picked by R, handed to L ----
foreach (PegObject obj in board.Objects.ToArray())
{
    await Pick(R, obj, log);
    await HandOff(R, L, obj, meet, log);
    Peg dest = board.Pegs.First(p => p.Left && p.Occupant == null);
    await Place(L, obj, dest, log);
}
await Hold(0.5f);
log.AppendLine("end: phase=" + task.Current + " onLeft=" + board.CountOn(true) + " drops=" + task.Drops + " running=" + hub.TaskRunning + " file=" + hub.SessionPath);
return log.ToString();
