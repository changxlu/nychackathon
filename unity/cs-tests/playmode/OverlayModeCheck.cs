using System.Linq;
using System.Text;
using SurgSim;
using SurgSim.Overlay;
using UnityEngine.UI;

// Play mode check of the assessed-session overlay rule (AGENTS.md Contract 4: "In `assessed` mode the
// attending answers questions about controls and safety only, no hints, and no quiz cards appear.").
// Run by hand in a Play mode editor, the way ../playtest.sh runs Autopilot.cs:
//   unity command script eval --timeout 200 --project-path unity -- --file unity/cs-tests/playmode/OverlayModeCheck.cs --timeout 180
// It needs the peg transfer scene that Bootstrap builds (TelemetryHub, PegTransferTask, OverlayRenderer).
//
// What it does, through OverlayRenderer.HandleCommand (the entry the socket uses):
//   1. practice session: a quiz and a hint are drawn, the quiz highlight is applied, a click on an option
//      writes one overlay_answer line (the positive control for everything below);
//   2. no task running: quiz, hint and caption are drawn as before;
//   3. an assessed task starts: the quiz and hint cards on screen are removed, the caption stays, a click
//      on a left-over quiz button answers nothing, the pause and the highlight of a removed quiz end;
//   4. during the assessed task: quiz and hint commands are not drawn, not highlighted and do not pause;
//      caption and label are drawn; overlay_clear works; the session file has no overlay_answer line;
//   5. after it: with no task running, and in the next practice session, quiz and hint are drawn again.
// Not covered: number keys (legacy Input cannot be injected from a script). The check is that
// QuizActive is false in the assessed session, which is the condition under which keys are not read.
//
// Side effects: it calls PegTransferTask.Restart() first, so do not run it during a session you want to
// keep. It writes three short session files (practice, assessed, practice), all closed without task_end
// because no transfer is done: validate_session.py --strict rejects them by design. Run it after the
// Autopilot session has been validated, since playtest.sh takes the newest file in the sessions folder.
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

// Commands are written with single quotes for readability, like Overlay/OverlayDebugKeys.cs.
static string J(string singleQuotedJson)
{
    return singleQuotedJson.Replace('\'', '"');
}

// True if an active UI Text contains the marker. Looks at the objects on the canvas, not at the
// renderer's own card list, so it does not depend on the code under test.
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
        foreach (Text t in b.GetComponentsInChildren<Text>())
            if (t != null && t.text != null && t.text.Contains(marker)) return b; // glass options: keycap Text comes first
    }
    return null;
}

// A small cube far below the table for "highlight" to act on. OverlayHighlighter tints through a
// per-material property block, so a non-empty block on material 0 means "highlighted now".
static GameObject Probe(string name, float x)
{
    GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
    go.name = name;
    Collider collider = go.GetComponent<Collider>();
    if (collider != null) UnityEngine.Object.Destroy(collider);
    go.transform.position = new Vector3(x, -5f, 0f);
    go.transform.localScale = Vector3.one * 0.01f;
    return go;
}

static bool Tinted(GameObject probe)
{
    var block = new MaterialPropertyBlock();
    probe.GetComponent<Renderer>().GetPropertyBlock(block, 0);
    return !block.isEmpty;
}

var log = new StringBuilder();
var hub = TelemetryHub.Instance;
var task = UnityEngine.Object.FindAnyObjectByType<PegTransferTask>();
var overlay = UnityEngine.Object.FindAnyObjectByType<OverlayRenderer>();
if (hub == null || task == null || overlay == null || !overlay.isActiveAndEnabled)
{
    log.AppendLine("FAILED  setup: hub=" + (hub != null) + " pegTask=" + (task != null) + " overlay=" + (overlay != null)
        + " (needs Play mode with the peg transfer scene built by Bootstrap)");
    log.Append("FAIL");
    return log.ToString();
}

string modeBefore = task.Mode;
float timeScaleBefore = Time.timeScale;
System.Func<string, Transform> resolveBefore = overlay.ResolveStructure;
var answers = new System.Collections.Generic.List<string>();
System.Action<string, int> onAnswered = (id, choice) => answers.Add(id + ":" + choice.ToString(System.Globalization.CultureInfo.InvariantCulture));
GameObject probeQuiz = Probe("OverlayModeCheck_probe_quiz", -0.05f);
GameObject probeLabel = Probe("OverlayModeCheck_probe_label", 0.05f);
log.AppendLine("start phase=" + task.Current + " mode=" + modeBefore + " running=" + hub.TaskRunning + " frame=" + Time.frameCount);

try
{
    overlay.Answered += onAnswered;
    // Test-only structure ids, resolved here and nowhere else; they never reach telemetry.
    overlay.ResolveStructure = id =>
        id == "omc_probe_quiz" ? probeQuiz.transform :
        id == "omc_probe_label" ? probeLabel.transform :
        resolveBefore != null ? resolveBefore(id) : null;
    overlay.ClearAll();

    // ---- 1. practice session: behaviour as before, and the positive control for the checks below ----
    task.Restart();                                  // Idle; a session that was running is closed without task_end
    if (task.Mode != "practice") task.ToggleMode();
    task.StartTask();                                // public for tests: header and task_start without a grasp
    string practiceHeader = hub.HeaderLine ?? "";
    string practicePath = hub.SessionPath;
    Check(log, hub.TaskRunning && practiceHeader.Contains("\"mode\":\"practice\"") && !overlay.RefusingQuizAndHints,
        "1 practice session running: running=" + hub.TaskRunning + " refusing=" + overlay.RefusingQuizAndHints + " header=" + practiceHeader);
    int frame0 = Time.frameCount;
    overlay.HandleCommand(J("{'cmd':'overlay_show','id':'omc_quiz_a','kind':'quiz','text':'[omc-quiz-a]','options':['opt-a-1','opt-a-2','opt-a-3'],'highlight':['omc_probe_quiz']}"));
    overlay.HandleCommand(J("{'cmd':'overlay_show','id':'omc_hint_a','kind':'hint','text':'[omc-hint-a]'}"));
    await Frames(3);
    Check(log, Time.frameCount >= frame0 + 3, "1 frames advance in Play mode (" + frame0 + " -> " + Time.frameCount + "); if not, nothing below is meaningful");
    Check(log, overlay.IsShown("omc_quiz_a") && OnScreen("[omc-quiz-a]") && overlay.QuizActive, "1 practice: quiz is drawn");
    Check(log, overlay.IsShown("omc_hint_a") && OnScreen("[omc-hint-a]"), "1 practice: hint is drawn");
    bool probeWorks = Tinted(probeQuiz);
    log.AppendLine(probeWorks ? "ok      1 practice: quiz highlight is applied to the probe"
                              : "SKIPPED highlight checks: the probe is not tinted in practice either, so they would prove nothing (unverified)");
    Button optionA = OptionButton("opt-a-2");
    if (optionA != null) optionA.onClick.Invoke();
    await Frames(2);
    Check(log, optionA != null && answers.Count == 1 && answers[0] == "omc_quiz_a:1", "1 practice: clicking option 2 raises Answered once: " + string.Join(",", answers));
    task.Restart();                                  // closes the practice session file
    if (string.IsNullOrEmpty(practicePath) || !System.IO.File.Exists(practicePath)) Check(log, false, "1 practice session file exists: " + practicePath);
    else
    {
        string[] answerLines = System.IO.File.ReadAllLines(practicePath).Where(l => l.Contains("\"event\":\"overlay_answer\"")).ToArray();
        Check(log, answerLines.Length == 1 && answerLines[0].Contains("\"id\":\"omc_quiz_a\"") && answerLines[0].Contains("\"choice\":1"),
            "1 practice session file has exactly one overlay_answer line: " + string.Join(" | ", answerLines));
    }

    // ---- 2. no task running: cards are drawn as before ----
    overlay.ClearAll();
    await Frames(1);
    overlay.HandleCommand(J("{'cmd':'overlay_show','id':'omc_quiz_sweep','kind':'quiz','text':'[omc-quiz-sweep]','options':['opt-sweep-1','opt-sweep-2'],'highlight':['omc_probe_quiz'],'pause':true}"));
    overlay.HandleCommand(J("{'cmd':'overlay_show','id':'omc_quiz_click','kind':'quiz','text':'[omc-quiz-click]','options':['opt-click-1','opt-click-2']}"));
    overlay.HandleCommand(J("{'cmd':'overlay_show','id':'omc_hint_b','kind':'hint','text':'[omc-hint-b]'}"));
    overlay.HandleCommand(J("{'cmd':'overlay_show','id':'omc_caption_b','kind':'caption','text':'[omc-caption-b]'}"));
    await Frames(3);
    Check(log, !hub.TaskRunning && !overlay.RefusingQuizAndHints
        && overlay.IsShown("omc_quiz_sweep") && OnScreen("[omc-quiz-sweep]") && overlay.IsShown("omc_quiz_click") && OnScreen("[omc-quiz-click]")
        && overlay.IsShown("omc_hint_b") && OnScreen("[omc-hint-b]") && overlay.IsShown("omc_caption_b") && OnScreen("[omc-caption-b]"),
        "2 no task running: quiz, hint and caption are drawn");
    Check(log, overlay.IsPausing, "2 no task running: a quiz with pause:true pauses (IsPausing=" + overlay.IsPausing + ")");
    if (probeWorks) Check(log, Tinted(probeQuiz), "2 no task running: quiz highlight is applied");

    // ---- 3. an assessed task starts: quiz and hint cards on screen are removed, nothing is answered ----
    task.ToggleMode();
    int answersBefore = answers.Count;
    task.StartTask();
    string assessedHeader = hub.HeaderLine ?? "";
    string assessedPath = hub.SessionPath;
    Check(log, hub.TaskRunning && task.Mode == "assessed" && assessedHeader.Contains("\"mode\":\"assessed\"") && overlay.RefusingQuizAndHints,
        "3 assessed session running: running=" + hub.TaskRunning + " refusing=" + overlay.RefusingQuizAndHints + " header=" + assessedHeader);
    // Still inside the call that started the task: the left-over card object exists, its button must not answer.
    Button leftOver = OptionButton("opt-click-2");
    if (leftOver != null) leftOver.onClick.Invoke();
    Check(log, leftOver != null && answers.Count == answersBefore && !overlay.QuizActive,
        "3 a click on a quiz card left over from before the start answers nothing (button found=" + (leftOver != null) + " answers=" + string.Join(",", answers) + ")");
    await Frames(3);
    Check(log, !overlay.IsShown("omc_quiz_sweep") && !OnScreen("[omc-quiz-sweep]") && !overlay.IsShown("omc_quiz_click") && !OnScreen("[omc-quiz-click]")
        && !overlay.IsShown("omc_hint_b") && !OnScreen("[omc-hint-b]"),
        "3 assessed start: the quiz and hint cards that were on screen are removed");
    Check(log, overlay.IsShown("omc_caption_b") && OnScreen("[omc-caption-b]"), "3 assessed start: the caption stays");
    Check(log, !overlay.IsPausing && Time.timeScale == timeScaleBefore, "3 assessed start: the pause of the removed quiz is released (timeScale=" + Time.timeScale.ToString("F2") + ")");
    if (probeWorks) Check(log, !Tinted(probeQuiz), "3 assessed start: the highlight of the removed quiz is restored");

    // ---- 4. during the assessed task: quiz and hint are refused, caption and label are drawn ----
    overlay.HandleCommand(J("{'cmd':'overlay_show','id':'omc_quiz_c','kind':'quiz','text':'[omc-quiz-c]','options':['opt-c-1','opt-c-2'],'highlight':['omc_probe_quiz'],'pause':true,'ttl_s':30}"));
    overlay.HandleCommand(J("{'cmd':'overlay_show','id':'omc_hint_c','kind':'hint','text':'[omc-hint-c]','highlight':['omc_probe_quiz']}"));
    overlay.HandleCommand(J("{'cmd':'overlay_show','id':'omc_caption_c','kind':'caption','text':'[omc-caption-c]'}"));
    overlay.HandleCommand(J("{'cmd':'overlay_show','id':'omc_label_c','kind':'label','text':'[omc-label-c]','highlight':['omc_probe_label']}"));
    await Frames(3);
    Check(log, !overlay.IsShown("omc_quiz_c") && !OnScreen("[omc-quiz-c]") && OptionButton("opt-c-") == null, "4 assessed: quiz is not drawn");
    Check(log, !overlay.IsShown("omc_hint_c") && !OnScreen("[omc-hint-c]"), "4 assessed: hint is not drawn");
    Check(log, overlay.IsShown("omc_caption_c") && OnScreen("[omc-caption-c]"), "4 assessed: caption is drawn");
    Check(log, overlay.IsShown("omc_label_c") && OnScreen("[omc-label-c]"), "4 assessed: label is drawn");
    Check(log, !overlay.QuizActive, "4 assessed: QuizActive is false, so number keys are not read");
    Check(log, !overlay.IsPausing && Time.timeScale == timeScaleBefore, "4 assessed: a refused quiz with pause:true does not pause (timeScale=" + Time.timeScale.ToString("F2") + ")");
    if (probeWorks)
    {
        Check(log, !Tinted(probeQuiz), "4 assessed: the highlight of a refused quiz or hint is not applied");
        Check(log, Tinted(probeLabel), "4 assessed: the highlight of a label is applied");
    }
    // A refused command changes nothing, also when its id is the id of a live card. overlay_clear works for any id.
    overlay.HandleCommand(J("{'cmd':'overlay_show','id':'omc_label_c','kind':'quiz','text':'[omc-quiz-over-label]','options':['opt-over-1','opt-over-2']}"));
    overlay.HandleCommand(J("{'cmd':'overlay_clear','id':'omc_quiz_c'}"));
    overlay.HandleCommand(J("{'cmd':'overlay_clear','id':'omc_caption_c'}"));
    await Frames(3);
    await Hold(0.2f); // with -hologramCards a cleared card fades out over 0.15 s before it is gone
    Check(log, overlay.IsShown("omc_label_c") && OnScreen("[omc-label-c]") && !OnScreen("[omc-quiz-over-label]") && !overlay.QuizActive,
        "4 assessed: a refused quiz does not replace a live label with the same id");
    Check(log, !overlay.IsShown("omc_caption_c") && !OnScreen("[omc-caption-c]") && overlay.IsShown("omc_caption_b"),
        "4 assessed: overlay_clear removes the card it names and no other");
    await Hold(0.3f);
    Check(log, answers.Count == answersBefore, "4 assessed: Answered was never raised: " + string.Join(",", answers));
    task.Restart();                                  // closes the assessed session file
    if (string.IsNullOrEmpty(assessedPath) || !System.IO.File.Exists(assessedPath)) Check(log, false, "4 assessed session file exists: " + assessedPath);
    else
    {
        string[] lines = System.IO.File.ReadAllLines(assessedPath);
        string[] events = lines.Where(l => l.Contains("\"event\":")).ToArray();
        Check(log, lines.Length > 0 && lines[0].Contains("\"mode\":\"assessed\""), "4 assessed session file: header says assessed (" + lines.Length + " lines)");
        Check(log, !lines.Any(l => l.Contains("overlay_answer")), "4 assessed session file: no overlay_answer line");
        Check(log, !lines.Any(l => l.Contains("omc_")), "4 assessed session file: no line names a card of this check");
        log.AppendLine("info    assessed session event lines: " + string.Join(" | ", events));
    }

    // ---- 5. after the assessed task: no task running, then practice again ----
    overlay.HandleCommand(J("{'cmd':'overlay_show','id':'omc_quiz_d','kind':'quiz','text':'[omc-quiz-d]','options':['opt-d-1','opt-d-2']}"));
    await Frames(3);
    Check(log, !hub.TaskRunning && !overlay.RefusingQuizAndHints && overlay.IsShown("omc_quiz_d") && OnScreen("[omc-quiz-d]"),
        "5 no task running after the assessed session: quiz is drawn");
    task.ToggleMode();
    task.StartTask();
    overlay.HandleCommand(J("{'cmd':'overlay_show','id':'omc_hint_d','kind':'hint','text':'[omc-hint-d]'}"));
    await Frames(3);
    Check(log, hub.TaskRunning && (hub.HeaderLine ?? "").Contains("\"mode\":\"practice\"") && !overlay.RefusingQuizAndHints
        && overlay.IsShown("omc_quiz_d") && OnScreen("[omc-quiz-d]") && overlay.IsShown("omc_hint_d") && OnScreen("[omc-hint-d]"),
        "5 practice session after an assessed one: the quiz on screen stays and a hint is drawn (mode is read per session)");
}
catch (System.Exception e)
{
    log.AppendLine("FAILED  exception: " + e);
}
finally
{
    overlay.Answered -= onAnswered;
    overlay.ClearAll();                              // also releases a pause, if a check above failed with one held
    overlay.ResolveStructure = resolveBefore;
    task.Restart();                                  // Idle; closes the last session of this check
    if (task.Mode != modeBefore) task.ToggleMode();
    if (Time.timeScale != timeScaleBefore) Time.timeScale = timeScaleBefore;
    UnityEngine.Object.Destroy(probeQuiz);
    UnityEngine.Object.Destroy(probeLabel);
}

log.Append(log.ToString().Contains("FAILED") ? "FAIL" : "PASS");
return log.ToString();
