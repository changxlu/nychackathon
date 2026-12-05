using System.Linq;
using System.Text;
using SurgSim;
using SurgSim.Overlay;
using UnityEngine.UI;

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

static async Task<bool> Pick(Grasper g, PegObject obj, StringBuilder log)
{
    Vector3 p = obj.transform.position;
    await Move(g, new Vector3(p.x, 0.04f, p.z), 0.35f);
    p = obj.transform.position;
    await Move(g, p + Vector3.up * 0.001f, 0.25f);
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
    await Pick(L, obj, log);
    if (n == 0) log.AppendLine("after first grasp phase=" + task.Current + " running=" + hub.TaskRunning + " session=" + hub.SessionId);
    await HandOff(L, R, obj, meet, log);

    if (n == 2)
    {
        // Deliberate drop: let go in mid-air between the peg groups.
        await Move(R, new Vector3(0f, 0.05f, 0.01f), 0.3f);
        R.SetClosed(false);
        await Hold(1.2f);
        log.AppendLine("after drop: drops=" + task.Drops + " airborne=" + obj.Airborne + " pos=" + obj.transform.position.ToString("F4"));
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
                Text t = b.GetComponentInChildren<Text>();
                if (t != null && t.text.Contains("common bile duct")) pick = b;
            }
            log.AppendLine("quiz button found=" + (pick != null));
            if (pick != null) pick.onClick.Invoke();
            await Hold(0.3f);
        }
    }

    Peg dest = board.Pegs.First(p => !p.Left && p.Occupant == null);
    await Place(R, obj, dest, log);
    n++;
}
log.AppendLine("after out: phase=" + task.Current + " onRight=" + board.CountOn(false) + " drops=" + task.Drops);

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
