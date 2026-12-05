using System.Linq;
using System.Text;
using SurgSim;
using SurgSim.Overlay;
using SurgSim.Shell;
using UnityEngine.UI;

// Play mode check of the hologram card switch (OverlayRenderer.hologramCards, command line -hologramCards;
// edu/hologram-card-spec.md, motion and dock only). Run by hand in a Play mode editor:
//   unity command script eval --timeout 200 --project-path unity -- --file unity/cs-tests/playmode/HologramCardCheck.cs --timeout 180
// Start the editor with -hologramCards to also check that the switch is read from the command line.
// It needs the peg transfer scene that Bootstrap builds (TelemetryHub, PegTransferTask, OverlayRenderer).
//
// Through OverlayRenderer.HandleCommand (the socket's entry), once with the switch off and once on:
//   - a quiz card is drawn, a click on an option raises Answered once and writes one overlay_answer line;
//   - off (default Dextra glass card, OverlayRenderer.BuildGlassCard): enters from alpha 0 and scale 0.96
//     (UiKit.Enter), overlay_clear removes the card at once;
//   - on: the card enters from alpha 0 and scale 0.92 and is at alpha 1 and scale 1 after the entrance;
//     a same-id replacement is at full alpha at once; overlay_clear takes the card out of IsShown at
//     once, leaves it unclickable while it fades, then destroys it; an answered card fades after its hold;
//     reduced motion keeps scale 1; an anchored card whose structure goes from behind the camera to in view
//     makes a fresh entrance (alpha back near 0) instead of sliding;
//   - surface: off draws the glass card (rounded Fill child at 0.72, no hologram glow, rim, scanlines or
//     accent stripe, option floor DextraTheme.SizeTag, a Skip link); on (spec section 2) draws a rounded fill, a 2-wide rim in the accent at
//     0.85, a glow from the edge to 12 outside with alpha 0.35 * (1 - d / 12)^2 and zero inside, static
//     scanlines (not under reduced motion), the stripe inset 8, option floor 16; captions only fade;
//     a fading card blocks clicks to the scene but answers nothing.
// Set HCC_SHOT=/path/shot.png in the editor's environment to save a screenshot of the quiz card (switch on).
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
        foreach (Text t in b.GetComponentsInChildren<Text>())
            if (t != null && t.text != null && t.text.Contains(marker)) return b; // glass options: keycap Text comes first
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

static Transform Child(GameObject card, string name) { return card != null ? card.transform.Find(name) : null; }

static int SiblingOf(GameObject card, System.Type type)
{
    if (card == null) return -1;
    for (int i = 0; i < card.transform.childCount; i++)
        if (card.transform.GetChild(i).GetComponent(type) != null) return i;
    return -1;
}

static float GlowAlphaAt(Image glow, int x, int y)
{
    Texture2D tex = glow != null && glow.sprite != null ? glow.sprite.texture : null;
    return tex != null && tex.isReadable ? tex.GetPixel(x, y).a : -1f;
}

static System.Collections.IEnumerator Shot(string path, System.Action done)
{
    yield return new WaitForEndOfFrame();
    Texture2D t = ScreenCapture.CaptureScreenshotAsTexture();
    if (t != null) { System.IO.File.WriteAllBytes(path, t.EncodeToPNG()); UnityEngine.Object.Destroy(t); done(); }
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
        else Check(log, a0 < 0.6f && s0 < 0.999f && s0 >= DextraTheme.EnterScaleFrom - 0.001f,
            tag + " first frame is mid glass entrance (UiKit.Enter, scale from " + F(DextraTheme.EnterScaleFrom) + "): alpha=" + F(a0) + " scale=" + F(s0));
        await Hold(0.35f);
        await Frames(1);
        Check(log, Alpha(card) == 1f && Scale(card) == 1f && OnScreen("[" + q + "]"), tag + " after the entrance: alpha=" + F(Alpha(card)) + " scale=" + F(Scale(card)));
        // Surface look (spec section 2).
        Image fill = card != null ? card.GetComponent<Image>() : null;
        Text optionText = null;
        if (OptionButton(q + "-1") != null)
            foreach (Text t in OptionButton(q + "-1").GetComponentsInChildren<Text>()) if (t.text.Contains(q + "-1")) optionText = t;
        Transform stripe = Child(card, "Accent");
        if (!on)
        {
            // Default glass card (OverlayRenderer.BuildGlassCard, UiKit.Glass): the root has no Image; a "Fill" child
            // carries the rounded sprite at DextraTheme.FillBar; no hologram surface, no accent stripe; a Skip link.
            Transform fillT = Child(card, "Fill");
            Image glassFill = fillT != null ? fillT.GetComponent<Image>() : null;
            Check(log, Child(card, "HoloGlow") == null && Child(card, "HoloRim") == null && Child(card, "HoloScan") == null
                && stripe == null && fill == null
                && glassFill != null && glassFill.sprite != null && glassFill.type == Image.Type.Sliced
                && Mathf.Abs(glassFill.color.a - DextraTheme.FillBar) < 0.001f && glassFill.raycastTarget,
                tag + " surface: glass card, rounded Fill at " + (glassFill != null ? F(glassFill.color.a) : "none")
                + " that takes raycasts, no glow, rim, scanlines or accent stripe");
            Check(log, optionText != null && optionText.resizeTextMinSize == DextraTheme.SizeTag && OnScreen("Skip"),
                tag + " surface: option best-fit floor " + DextraTheme.SizeTag + " (" + (optionText != null ? optionText.resizeTextMinSize.ToString() : "none") + "), Skip link shown");
        }
        else
        {
            Transform glowT = Child(card, "HoloGlow"), rimT = Child(card, "HoloRim"), scanT = Child(card, "HoloScan");
            Image glow = glowT != null ? glowT.GetComponent<Image>() : null;
            Image rim = rimT != null ? rimT.GetComponent<Image>() : null;
            Check(log, fill != null && fill.sprite != null && fill.type == Image.Type.Sliced && fill.sprite.border.x == 8f
                && Mathf.Abs(fill.color.a - 0.72f) < 0.001f,
                tag + " surface: rounded fill, radius 8 slice, fill alpha 0.72 (" + (fill != null ? F(fill.color.a) : "none") + ")");
            Vector2 cardSize = ((RectTransform)card.transform).rect.size;
            Vector2 glowSize = glowT != null ? ((RectTransform)glowT).rect.size : Vector2.zero;
            float edge = GlowAlphaAt(glow, 11, 24), inside = GlowAlphaAt(glow, 24, 24), outer = GlowAlphaAt(glow, 0, 24);
            float wantEdge = 0.35f * Mathf.Pow(1f - 0.5f / 12f, 2f);
            Check(log, glow != null && !glow.raycastTarget && glowSize == cardSize + new Vector2(24f, 24f)
                && Mathf.Abs(edge - wantEdge) < 0.01f && inside == 0f && outer < 0.01f && outer >= 0f,
                tag + " surface: glow reaches 12 outside (" + cardSize + " -> " + glowSize + "), alpha just outside "
                + F(edge) + " (want " + F(wantEdge) + "), inside " + F(inside) + ", at 12 out " + F(outer));
            Check(log, rim != null && !rim.raycastTarget && Mathf.Abs(rim.color.a - 0.85f) < 0.001f
                && Mathf.Abs(rim.color.b - 0.98f) < 0.001f && rim.sprite != null && rim.sprite.texture.GetPixel(12, 0).a > 0.9f
                && rim.sprite.texture.GetPixel(12, 4).a == 0f,
                tag + " surface: 2-wide rim in the quiz accent at alpha 0.85 (" + (rim != null ? rim.color.ToString() : "none") + ")");
            Check(log, stripe != null && ((RectTransform)stripe).sizeDelta.y == -16f, tag + " surface: accent stripe inset 8 top and bottom");
            Image scan = scanT != null ? scanT.GetComponent<Image>() : null;
            Color line = scan != null ? scan.sprite.texture.GetPixel(0, 0) : Color.white;
            Check(log, scan != null && scan.type == Image.Type.Tiled && !scan.raycastTarget && line.a <= 0.06f && line.r == 0f
                && scan.sprite.texture.height == 3,
                tag + " surface: static scanlines 3 apart, at most 6 percent darker (line alpha " + F(line.a) + ")");
            int textIndex = SiblingOf(card, typeof(Text)), rimIndex = rimT != null ? rimT.GetSiblingIndex() : 99;
            int scanIndex = scanT != null ? scanT.GetSiblingIndex() : 99;
            Check(log, textIndex > rimIndex && textIndex > scanIndex && glowT != null && glowT.GetSiblingIndex() == 0,
                tag + " surface: glow first, scanlines and rim under the text (glow 0, scan " + scanIndex + ", rim " + rimIndex + ", text " + textIndex + ")");
            Check(log, optionText != null && optionText.resizeTextMinSize == 16, tag + " surface: option best-fit floor 16");
            string shot = System.Environment.GetEnvironmentVariable("HCC_SHOT");
            if (!string.IsNullOrEmpty(shot))
            {
                bool saved = false;
                overlay.StartCoroutine(Shot(shot, () => saved = true));
                await Frames(4);
                log.AppendLine("info    screenshot " + shot + " saved=" + saved);
            }
        }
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
        {
            CanvasGroup cg = cleared != null ? cleared.GetComponent<CanvasGroup>() : null;
            Check(log, !overlay.IsShown(c) && unclickableAtOnce && cleared != null && Alpha(cleared) < 1f && Alpha(cleared) > 0f
                && cg != null && cg.blocksRaycasts,
                tag + " overlay_clear: out of IsShown at once, fading, does not answer but still blocks clicks to the scene (alpha="
                + F(Alpha(cleared)) + " blocksRaycasts=" + (cg != null && cg.blocksRaycasts) + ")");
        }
        else
            Check(log, !overlay.IsShown(c) && cleared == null, tag + " overlay_clear: removed at once");
        await Hold(0.2f);
        await Frames(2);
        Check(log, CardObject("hint", c) == null, tag + " cleared card is destroyed");

        if (!on) continue;

        // A click on a quiz card that is fading out answers nothing.
        overlay.HandleCommand(J("{'cmd':'overlay_show','id':'hcc_x','kind':'quiz','text':'[hcc-x]','options':['hcc-x-1','hcc-x-2']}"));
        await Hold(0.3f);
        overlay.HandleCommand(J("{'cmd':'overlay_clear','id':'hcc_x'}"));
        await Frames(1);
        int before = answers.Count;
        Button fading = OptionButton("hcc-x-1");
        if (fading != null) fading.onClick.Invoke();
        Check(log, fading != null && answers.Count == before, tag + " a click on a fading quiz card answers nothing (answers " + before + " -> " + answers.Count + ")");
        await Hold(0.25f);

        // Captions gain the fades only: no surface, no scale.
        overlay.HandleCommand(J("{'cmd':'overlay_show','id':'hcc_cap','kind':'caption','text':'[hcc-cap]'}"));
        await Frames(1);
        GameObject cap = CardObject("caption", "hcc_cap");
        float capA0 = Alpha(cap);
        Check(log, cap != null && capA0 < 0.6f && Scale(cap) == 1f && Child(cap, "HoloGlow") == null && Child(cap, "HoloRim") == null,
            tag + " caption: fades in (alpha=" + F(capA0) + "), scale 1, no glow or rim");
        await Hold(0.35f);
        await Frames(1);
        Check(log, Alpha(cap) == 1f || Alpha(cap) == 0.3f, tag + " caption: full alpha after the entrance (or 0.3 under a tip): " + F(Alpha(cap)));
        overlay.ClearAll();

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
        Check(log, rm != null && Child(rm, "HoloScan") == null && Child(rm, "HoloGlow") != null && Child(rm, "HoloRim") != null,
            tag + " reduced motion: no scanlines, glow and rim stay");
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
