using System.Linq;
using System.Text;
using SurgSim;
using SurgSim.Overlay;
using UnityEngine.UI;

// Play mode check of the hologram card switch (OverlayRenderer.hologramCards, command line -hologramCards;
// edu/hologram-card-spec.md, motion and dock only). Run by hand in a Play mode editor:
//   unity command script eval --timeout 200 --project-path unity -- --file unity/cs-tests/playmode/HologramCardCheck.cs --timeout 180
// Start the editor with -hologramCards to also check that the switch is read from the command line.
// It needs the peg transfer scene that Bootstrap builds (TelemetryHub, PegTransferTask, OverlayRenderer).
//
// Through OverlayRenderer.HandleCommand (the socket's entry), once with the switch off and once on:
//   - a quiz card is drawn, a click on an option raises Answered once and writes one overlay_answer line;
//   - off: no fade or scale, overlay_clear removes the card at once (behaviour before the switch);
//   - on: the card enters from alpha 0 and scale 0.92 and is at alpha 1 and scale 1 after the entrance;
//     a same-id replacement is at full alpha at once; overlay_clear takes the card out of IsShown at
//     once, leaves it unclickable while it fades, then destroys it; an answered card fades after its hold;
//     reduced motion keeps scale 1; an anchored card whose structure goes from behind the camera to in view
//     makes a fresh entrance (alpha back near 0) instead of sliding.
// Side effects: calls PegTransferTask.Restart(), writes two short practice session files closed without
// task_end (validate_session.py --strict rejects them by design). Restores the switch and settings it changed.
// A check that does not hold writes a line starting with "FAILED". The returned log ends with PASS or FAIL.

static async Task Frames(int n)
{
    int until = Time.frameCount + n;
    float t0 = Time.realtimeSinceStartup;
    while (Time.frameCount < until && Time.realtimeSinceStartup - t0 < 10f) await Task.Yield();
}

static async Task Hold(float secs)
{
    float t0 = Time.unscaledTime;
    while (Time.unscaledTime - t0 < secs) await Task.Yield();
}

static void Check(StringBuilder log, bool ok, string what)
{
    log.AppendLine((ok ? "ok      " : "FAILED  ") + what);
}

static string J(string singleQuotedJson) { return singleQuotedJson.Replace('\'', '"'); }

static bool OnScreen(string marker)
{
    foreach (Text t in UnityEngine.Object.FindObjectsByType<Text>(FindObjectsSortMode.None))
        if (t != null && t.isActiveAndEnabled && t.text != null && t.text.Contains(marker)) return true;
    return false;
}

static Button OptionButton(string marker)
{
    foreach (Button b in UnityEngine.Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
    {
        Text t = b.GetComponentInChildren<Text>();
        if (t != null && t.text != null && t.text.Contains(marker)) return b;
    }
    return null;
}

static GameObject CardObject(string kind, string id) { return GameObject.Find("Card_" + kind + "_" + id); }

static float Alpha(GameObject card)
{
    if (card == null) return -1f;
    CanvasGroup g = card.GetComponent<CanvasGroup>();
    return g != null ? g.alpha : 1f;
}

static float Scale(GameObject card) { return card != null ? card.transform.localScale.x : -1f; }

static bool Clickable(GameObject card)
{
    if (card == null) return false;
    CanvasGroup g = card.GetComponent<CanvasGroup>();
    return g == null || (g.interactable && g.blocksRaycasts);
}

static string F(float v) { return v.ToString("F3", System.Globalization.CultureInfo.InvariantCulture); }

static int AnswerLines(string path, string id)
{
    if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return -1;
    return System.IO.File.ReadAllLines(path).Count(l => l.Contains("\"event\":\"overlay_answer\"") && l.Contains("\"id\":\"" + id + "\""));
}

var log = new StringBuilder();
var hub = TelemetryHub.Instance;
var task = UnityEngine.Object.FindAnyObjectByType<PegTransferTask>();
var overlay = UnityEngine.Object.FindAnyObjectByType<OverlayRenderer>();
if (hub == null || task == null || overlay == null || !overlay.isActiveAndEnabled)
{
    log.AppendLine("FAILED  setup: hub=" + (hub != null) + " pegTask=" + (task != null) + " overlay=" + (overlay != null));
    log.Append("FAIL");
    return log.ToString();
}

bool flagOnCommandLine = RepoPaths.HasFlag("-hologramCards");
bool holoBefore = overlay.hologramCards, reducedBefore = overlay.reducedMotion;
float holdBefore = overlay.answeredHoldSeconds;
System.Func<string, Transform> resolveBefore = overlay.ResolveStructure;
var answers = new System.Collections.Generic.List<string>();
System.Action<string, int> onAnswered = (id, choice) => answers.Add(id + ":" + choice);
GameObject probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
probe.name = "HologramCardCheck_probe";
UnityEngine.Object.Destroy(probe.GetComponent<Collider>());
probe.transform.localScale = Vector3.one * 0.01f;

log.AppendLine("start: -hologramCards on command line=" + flagOnCommandLine + " hologramCards=" + holoBefore + " reducedMotion=" + reducedBefore);
if (flagOnCommandLine) Check(log, holoBefore, "the -hologramCards switch is read at start (hologramCards=" + holoBefore + ")");

try
{
    overlay.Answered += onAnswered;
    overlay.ResolveStructure = id => id == "hcc_probe" ? probe.transform : resolveBefore != null ? resolveBefore(id) : null;
    overlay.answeredHoldSeconds = 0.3f;

    foreach (bool on in new[] { false, true })
    {
        string tag = on ? "on " : "off";
        overlay.ClearAll();
        overlay.hologramCards = on;
        overlay.reducedMotion = false;
        answers.Clear();
        task.Restart();
        if (task.Mode != "practice") task.ToggleMode();
        task.StartTask();
        string path = hub.SessionPath;
        string q = on ? "hcc_q_on" : "hcc_q_off";

        // Quiz card drawn, then answered.
        overlay.HandleCommand(J("{'cmd':'overlay_show','id':'" + q + "','kind':'quiz','text':'[" + q + "]','options':['" + q + "-1','" + q + "-2']}"));
        await Frames(1);
        GameObject card = CardObject("quiz", q);
        float a0 = Alpha(card), s0 = Scale(card);
        Check(log, overlay.IsShown(q) && card != null && overlay.QuizActive, tag + " quiz card is drawn (IsShown, object, QuizActive)");
        if (on) Check(log, a0 < 0.6f && s0 < 0.999f && s0 >= 0.919f, tag + " first frame is mid-entrance: alpha=" + F(a0) + " scale=" + F(s0));
        else Check(log, a0 == 1f && s0 == 1f, tag + " first frame at full alpha and scale (no motion): alpha=" + F(a0) + " scale=" + F(s0));
        await Hold(0.35f);
        await Frames(1);
        Check(log, Alpha(card) == 1f && Scale(card) == 1f && OnScreen("[" + q + "]"), tag + " after the entrance: alpha=" + F(Alpha(card)) + " scale=" + F(Scale(card)));
        Button option = OptionButton(q + "-2");
        if (option != null) option.onClick.Invoke();
        await Frames(1);
        Check(log, option != null && answers.Count == 1 && answers[0] == q + ":1", tag + " click on option 2 raises Answered once: " + string.Join(",", answers));
        await Hold(0.3f + 0.05f);
        await Frames(2);
        Check(log, !overlay.IsShown(q), tag + " answered card leaves the card list after its hold");
        await Hold(0.3f);
        await Frames(2);
        Check(log, CardObject("quiz", q) == null && !OnScreen("[" + q + "]"), tag + " answered card is destroyed (on: after its fade)");
        task.Restart(); // closes the session file
        Check(log, AnswerLines(path, q) == 1, tag + " session file has exactly one overlay_answer line for " + q + " (" + AnswerLines(path, q) + ") " + path);

        // overlay_clear.
        string c = on ? "hcc_c_on" : "hcc_c_off";
        overlay.HandleCommand(J("{'cmd':'overlay_show','id':'" + c + "','kind':'hint','text':'[" + c + "]'}"));
        await Hold(0.35f);
        overlay.HandleCommand(J("{'cmd':'overlay_clear','id':'" + c + "'}"));
        await Frames(1);
        GameObject cleared = CardObject("hint", c);
        bool unclickableAtOnce = cleared != null && !Clickable(cleared);
        await Hold(0.07f); // mid-fade (0.15 s, ease-in cubic): one batchmode frame is too short to move alpha off 1
        await Frames(1);
        if (on)
            Check(log, !overlay.IsShown(c) && unclickableAtOnce && cleared != null && Alpha(cleared) < 1f && Alpha(cleared) > 0f,
                tag + " overlay_clear: out of IsShown at once, still fading and unclickable (alpha=" + F(Alpha(cleared)) + ")");
        else
            Check(log, !overlay.IsShown(c) && cleared == null, tag + " overlay_clear: removed at once");
        await Hold(0.2f);
        await Frames(2);
        Check(log, CardObject("hint", c) == null, tag + " cleared card is destroyed");

        if (!on) continue;

        // Same-id replacement: full alpha at once.
        overlay.HandleCommand(J("{'cmd':'overlay_show','id':'hcc_r','kind':'label','text':'[hcc-r-1]'}"));
        await Hold(0.35f);
        overlay.HandleCommand(J("{'cmd':'overlay_show','id':'hcc_r','kind':'label','text':'[hcc-r-2]'}"));
        await Frames(1);
        GameObject replaced = CardObject("label", "hcc_r");
        Check(log, replaced != null && Alpha(replaced) == 1f && Scale(replaced) == 1f && OnScreen("[hcc-r-2]") && !OnScreen("[hcc-r-1]"),
            tag + " same-id replacement is at full alpha at once (alpha=" + F(Alpha(replaced)) + ")");
        overlay.ClearAll();

        // Reduced motion: no scale.
        overlay.reducedMotion = true;
        overlay.HandleCommand(J("{'cmd':'overlay_show','id':'hcc_rm','kind':'hint','text':'[hcc-rm]'}"));
        await Frames(1);
        GameObject rm = CardObject("hint", "hcc_rm");
        Check(log, rm != null && Scale(rm) == 1f && Alpha(rm) < 1f, tag + " reduced motion: scale 1 while fading in (alpha=" + F(Alpha(rm)) + " scale=" + F(Scale(rm)) + ")");
        await Hold(0.15f);
        await Frames(1);
        Check(log, Alpha(rm) == 1f, tag + " reduced motion: full alpha after 0.1 s (alpha=" + F(Alpha(rm)) + ")");
        overlay.reducedMotion = false;
        overlay.ClearAll();

        // Dock change is a fresh entrance.
        Camera cam = overlay.targetCamera != null ? overlay.targetCamera : Camera.main;
        if (cam == null) Check(log, false, tag + " dock: no camera");
        else
        {
            probe.transform.position = cam.transform.position - cam.transform.forward * 1f; // behind the camera: docked
            overlay.HandleCommand(J("{'cmd':'overlay_show','id':'hcc_d','kind':'label','text':'[hcc-d]','anchor':'hcc_probe'}"));
            await Hold(0.35f);
            await Frames(1);
            GameObject docked = CardObject("label", "hcc_d");
            Vector2 dockedPos = docked != null ? ((RectTransform)docked.transform).anchoredPosition : Vector2.zero;
            Check(log, docked != null && Alpha(docked) == 1f, tag + " dock: anchored card behind the camera is shown docked at " + dockedPos);
            probe.transform.position = cam.transform.position + cam.transform.forward * 0.3f + cam.transform.right * 0.05f; // in view
            await Frames(2);
            Vector2 besidePos = docked != null ? ((RectTransform)docked.transform).anchoredPosition : Vector2.zero;
            Check(log, docked != null && Alpha(docked) < 0.6f && (besidePos - dockedPos).magnitude > 1f,
                tag + " dock: structure in view -> card moves beside it with a fresh entrance (alpha=" + F(Alpha(docked)) + " pos " + dockedPos + " -> " + besidePos + ")");
        }
        overlay.ClearAll();
    }
}
catch (System.Exception e)
{
    log.AppendLine("FAILED  exception: " + e);
}
finally
{
    overlay.Answered -= onAnswered;
    overlay.ResolveStructure = resolveBefore;
    overlay.ClearAll();
    overlay.hologramCards = holoBefore;
    overlay.reducedMotion = reducedBefore;
    overlay.answeredHoldSeconds = holdBefore;
    UnityEngine.Object.Destroy(probe);
    task.Restart();
}

bool pass = !log.ToString().Contains("FAILED");
log.Append(pass ? "PASS" : "FAIL");
return log.ToString();
