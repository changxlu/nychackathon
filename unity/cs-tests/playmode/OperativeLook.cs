// Run in Play mode with: unity command script eval --file cs-tests/playmode/OperativeLook.cs
// Checks the optional operative look (SurgSim.Visual: TissueLook, ScopeView, ScopeLight) on case_001:
// each effect turns on and off, materials and lights come back exactly, an overlay highlight still
// pulses on top and is fully removed, a case switch is dressed automatically, and nothing logs an error.
// Returns JSON: {"pass":bool,"checks":{name:bool},"errors":n,"first_errors":[...],"notes":[...]}.
// Stylised for orientation, not a validated tissue appearance. Not for clinical use.
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using SurgSim;
using SurgSim.Overlay;
using SurgSim.Visual;

static string Esc(string s)
{
    if (s == null) return "";
    var b = new StringBuilder();
    foreach (char ch in s)
    {
        if (ch == '"') b.Append("\\\"");
        else if (ch == '\\') b.Append("\\\\");
        else if (ch == '\n') b.Append("\\n");
        else if (ch == '\r') b.Append("\\r");
        else if (ch == '\t') b.Append("\\t");
        else if (ch < ' ') b.Append(' ');
        else b.Append(ch);
    }
    return b.ToString();
}

static string F(double v) { return v.ToString("0.####", CultureInfo.InvariantCulture); }

static void Chk(List<KeyValuePair<string, bool>> checks, List<string> notes, string name, bool ok, string why)
{
    checks.Add(new KeyValuePair<string, bool>(name, ok));
    if (!ok && !string.IsNullOrEmpty(why)) notes.Add(name + ": " + why);
}

static async System.Threading.Tasks.Task Frames(int n)
{
    int target = Time.frameCount + n;
    var sw = System.Diagnostics.Stopwatch.StartNew();
    while (Time.frameCount < target && sw.ElapsedMilliseconds < 5000) await System.Threading.Tasks.Task.Yield();
}

static async System.Threading.Tasks.Task Hold(float secs)
{
    var sw = System.Diagnostics.Stopwatch.StartNew();
    while (sw.ElapsedMilliseconds < secs * 1000f) await System.Threading.Tasks.Task.Yield();
}

static List<Renderer> CaseRenderers(CaseLoader c)
{
    var list = new List<Renderer>();
    if (c == null) return list;
    foreach (AnatomyStructure st in c.Structures)
    {
        if (st == null) continue;
        foreach (Renderer r in st.GetComponentsInChildren<Renderer>(true))
            if (r is MeshRenderer || r is SkinnedMeshRenderer) list.Add(r);
    }
    return list;
}

static AnatomyStructure Owner(Renderer r) { return r != null ? r.GetComponentInParent<AnatomyStructure>() : null; }

static Dictionary<Renderer, Material[]> SnapMaterials(List<Renderer> rs)
{
    var d = new Dictionary<Renderer, Material[]>();
    foreach (Renderer r in rs) d[r] = r.sharedMaterials; // Unity returns a fresh array: the references are what we keep
    return d;
}

static Dictionary<Material, Color> SnapColors(List<Renderer> rs)
{
    var d = new Dictionary<Material, Color>();
    foreach (Renderer r in rs)
        foreach (Material m in r.sharedMaterials)
            if (m != null && !d.ContainsKey(m) && m.HasProperty("_Color")) d[m] = m.GetColor("_Color");
    return d;
}

// Every slot is reference-equal to the snapshot and the array lengths match.
static bool SameMaterials(Dictionary<Renderer, Material[]> snap, out string why)
{
    why = null;
    foreach (KeyValuePair<Renderer, Material[]> kv in snap)
    {
        if (kv.Key == null) { why = "a renderer was destroyed"; return false; }
        Material[] now = kv.Key.sharedMaterials;
        if (now.Length != kv.Value.Length) { why = kv.Key.name + " has " + now.Length + " materials, was " + kv.Value.Length; return false; }
        for (int i = 0; i < now.Length; i++)
            if (!ReferenceEquals(now[i], kv.Value[i])) { why = kv.Key.name + " slot " + i + " is " + (now[i] != null ? now[i].name : "null") + ", was " + (kv.Value[i] != null ? kv.Value[i].name : "null"); return false; }
    }
    return true;
}

// No renderer-wide block and no per-material block on any slot.
static bool BlocksEmpty(List<Renderer> rs, MaterialPropertyBlock scratch, out string why)
{
    why = null;
    foreach (Renderer r in rs)
    {
        if (r == null) continue;
        r.GetPropertyBlock(scratch);
        if (!scratch.isEmpty) { why = r.name + " has a renderer-wide property block"; return false; }
        int n = r.sharedMaterials.Length;
        for (int i = 0; i < n; i++)
        {
            r.GetPropertyBlock(scratch, i);
            if (!scratch.isEmpty) { why = r.name + " slot " + i + " has a property block"; return false; }
        }
    }
    return true;
}

static bool AnyErrorShader(List<Renderer> rs)
{
    foreach (Renderer r in rs)
    {
        if (r == null) continue;
        foreach (Material m in r.sharedMaterials)
            if (m != null && m.shader != null && m.shader.name == "Hidden/InternalErrorShader") return true;
    }
    return false;
}

static int CountMaterialsWithShader(string shaderName)
{
    int n = 0;
    foreach (Material m in Resources.FindObjectsOfTypeAll<Material>())
        if (m != null && m.shader != null && m.shader.name == shaderName) n++;
    return n;
}

static List<Light> DirectionalLights()
{
    var list = new List<Light>();
    foreach (Light l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        if (l != null && l.type == LightType.Directional && l.enabled && l.gameObject.activeInHierarchy) list.Add(l); // what ScopeLight dims
    return list;
}

static Dictionary<Light, float> SnapIntensities(List<Light> lights)
{
    var d = new Dictionary<Light, float>();
    foreach (Light l in lights) d[l] = l.intensity;
    return d;
}

static bool LightsRestored(Dictionary<Light, float> snap, Color ambient, out string why)
{
    why = null;
    Color a = RenderSettings.ambientLight;
    if (a.r != ambient.r || a.g != ambient.g || a.b != ambient.b || a.a != ambient.a) { why = "ambient is " + a + ", was " + ambient; return false; }
    foreach (KeyValuePair<Light, float> kv in snap)
        if (kv.Key != null && kv.Key.intensity != kv.Value) { why = kv.Key.name + " intensity " + kv.Key.intensity + ", was " + kv.Value; return false; }
    return true;
}

static Texture2D Grab(Camera cam, RenderTexture rt, Texture2D tex)
{
    RenderTexture prevTarget = cam.targetTexture;
    RenderTexture prevActive = RenderTexture.active;
    cam.targetTexture = rt;
    cam.Render();
    RenderTexture.active = rt;
    tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
    tex.Apply();
    RenderTexture.active = prevActive;
    cam.targetTexture = prevTarget;
    return tex;
}

static float MaxDiff(Color a, Color b)
{
    return Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)));
}

static bool Near(float a, float b) { return Mathf.Abs(a - b) <= 1e-5f; }

static bool AllMoist(List<Renderer> rs)
{
    if (rs == null || rs.Count == 0) return false;
    foreach (Renderer r in rs)
    {
        if (r == null) continue;
        foreach (Material m in r.sharedMaterials)
            if (m == null || m.shader == null || m.shader.name != "SurgSim/MoistTissue") return false;
    }
    return true;
}

static float Luma(Color c) { return 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b; }

// TissueLook is on: every slot that had a _Color material now uses MoistTissue with the same base colour,
// hand_modeled structures are striped and matte, auto ones are glossy and plain.
static bool CheckDressed(Dictionary<Renderer, Material[]> snap, Dictionary<Material, Color> colors, string prefix,
                         List<KeyValuePair<string, bool>> checks, List<string> notes)
{
    bool shaderOk = true, lengthOk = true, colorOk = true, handOk = true, autoOk = true, swappedAll = true;
    string why = null;
    foreach (KeyValuePair<Renderer, Material[]> kv in snap)
    {
        Renderer r = kv.Key;
        if (r == null) continue;
        Material[] now = r.sharedMaterials;
        if (now.Length != kv.Value.Length) { lengthOk = false; why = r.name + " material count changed"; continue; }
        AnatomyStructure st = Owner(r);
        bool hand = st != null && st.Origin == "hand_modeled";
        for (int i = 0; i < now.Length; i++)
        {
            Material orig = kv.Value[i];
            if (orig == null || !orig.HasProperty("_Color")) continue;
            Material m = now[i];
            if (m == null || m.shader == null || m.shader.name != "SurgSim/MoistTissue")
            {
                shaderOk = false; swappedAll = false;
                why = r.name + " slot " + i + " shader is " + (m != null && m.shader != null ? m.shader.name : "null");
                continue;
            }
            Color want;
            if (colors.TryGetValue(orig, out want))
            {
                Color got = m.GetColor("_Color");
                if (MaxDiff(got, want) > 1e-5f || Mathf.Abs(got.a - want.a) > 1e-5f) { colorOk = false; why = r.name + " _Color " + got + ", want " + want; }
            }
            float hatch = m.HasProperty("_Hatch") ? m.GetFloat("_Hatch") : -1f;
            float spec = m.HasProperty("_SpecStrength") ? m.GetFloat("_SpecStrength") : -1f;
            if (hand && !(hatch > 0f && spec == 0f)) { handOk = false; why = (st != null ? st.Id : r.name) + " hand_modeled hatch " + F(hatch) + " spec " + F(spec); }
            if (!hand && !(hatch == 0f && spec > 0f)) { autoOk = false; why = (st != null ? st.Id : r.name) + " auto hatch " + F(hatch) + " spec " + F(spec); }
        }
    }
    Chk(checks, notes, prefix + "_shader_is_moist_tissue", shaderOk && swappedAll, why);
    Chk(checks, notes, prefix + "_material_count_unchanged", lengthOk, why);
    Chk(checks, notes, prefix + "_base_colour_kept", colorOk, why);
    Chk(checks, notes, prefix + "_hand_modeled_striped_matte", handOk, why);
    Chk(checks, notes, prefix + "_auto_glossy_plain", autoOk, why);
    return shaderOk && swappedAll && lengthOk && colorOk && handOk && autoOk;
}

// After hl.Tick(): some renderer under root has a per-material block whose _Color differs from the base colour.
static bool HighlightVisible(Transform root, Dictionary<Material, Color> colors, Dictionary<Renderer, Material[]> snap, MaterialPropertyBlock scratch)
{
    if (root == null) return false;
    int colorId = Shader.PropertyToID("_Color");
    foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
    {
        Material[] orig;
        if (!snap.TryGetValue(r, out orig)) continue;
        for (int i = 0; i < orig.Length; i++)
        {
            r.GetPropertyBlock(scratch, i);
            if (scratch.isEmpty) continue;
            Color baseColor;
            if (orig[i] == null || !colors.TryGetValue(orig[i], out baseColor)) continue;
            if (MaxDiff(scratch.GetColor(colorId), baseColor) > 1e-3f) return true;
        }
    }
    return false;
}

var checks = new List<KeyValuePair<string, bool>>();
var notes = new List<string>();
var firstErrors = new List<string>();
int errorCount = 0;
Application.LogCallback onLog = (msg, stack, type) =>
{
    if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
    {
        errorCount++;
        if (firstErrors.Count < 5) firstErrors.Add(type + ": " + msg);
    }
};
Application.logMessageReceived += onLog;

var scratch = new MaterialPropertyBlock();
CaseView view = UnityEngine.Object.FindAnyObjectByType<CaseView>();
bool caseOk = false;
Dictionary<Renderer, Material[]> snap = null;
Dictionary<Material, Color> colors = null;
List<Renderer> renderers = null;
string why;

// ---- Load case_001 and snapshot the untouched materials ----
try
{
    Chk(checks, notes, "case_view_found", view != null, "no CaseView in the scene");
    if (view != null)
    {
        caseOk = await view.Show("case_001");
        Chk(checks, notes, "case_001_loaded", caseOk && view.Current != null, "CaseView.Show(case_001) returned false");
    }
    if (caseOk)
    {
        renderers = CaseRenderers(view.Current);
        snap = SnapMaterials(renderers);
        colors = SnapColors(renderers);
        Chk(checks, notes, "case_001_has_renderers", renderers.Count > 0, "no renderers under the structures");
        Chk(checks, notes, "baseline_no_property_blocks", BlocksEmpty(renderers, scratch, out why), why);
    }
}
catch (System.Exception e) { Chk(checks, notes, "load_no_exception", false, e.ToString()); caseOk = false; }

// ---- TissueLook ----
TissueLook tl = null;
if (caseOk)
{
    try
    {
        tl = TissueLook.Ensure();
        Chk(checks, notes, "tissue_ensure_not_on", tl != null && !tl.IsOn, "Ensure() must not turn the effect on");
        Chk(checks, notes, "tissue_instance_set", tl != null && ReferenceEquals(TissueLook.Instance, tl), "Instance is not the Ensure() result");

        // The table in operative-look.md: stylised art choices, checked so docs and code agree.
        var pSoft = TissueLook.ParamsFor("soft", "auto");
        var pHand = TissueLook.ParamsFor("duct", "hand_modeled");
        var pUnknown = TissueLook.ParamsFor("no_such_tissue", "auto");
        Chk(checks, notes, "tissue_params_soft", Near(pSoft.Gloss, 24f) && Near(pSoft.SpecStrength, 0.35f) && Near(pSoft.Wrap, 0.5f) && Near(pSoft.FresnelStrength, 0.25f) && Near(pSoft.FresnelPower, 4f) && pSoft.Hatch == 0f,
            "soft params differ from the approach table");
        Chk(checks, notes, "tissue_params_hand_modeled", pHand.SpecStrength == 0f && pHand.FresnelStrength == 0f && Near(pHand.Wrap, 1f) && Near(pHand.Hatch, 0.18f) && Near(pHand.HatchPeriod, 0.004f),
            "hand_modeled params differ from the approach table");
        Chk(checks, notes, "tissue_params_unknown_is_soft", Near(pUnknown.Gloss, pSoft.Gloss) && Near(pUnknown.SpecStrength, pSoft.SpecStrength) && Near(pUnknown.Wrap, pSoft.Wrap),
            "unknown tissue does not fall back to soft");

        tl.On();
        tl.Refresh();
        Chk(checks, notes, "tissue_shader_available", tl.ShaderAvailable, "MoistTissue shader missing or unsupported, so nothing was dressed");
        if (tl.ShaderAvailable)
        {
            Chk(checks, notes, "tissue_is_on", tl.IsOn, "IsOn false after On()");
            tl.On(); // idempotent
            tl.Refresh();
            CheckDressed(snap, colors, "tissue", checks, notes);
            Chk(checks, notes, "tissue_no_error_shader", !AnyErrorShader(renderers), "a renderer uses Hidden/InternalErrorShader");
            Chk(checks, notes, "tissue_dressed_count_positive", tl.DressedRendererCount > 0, "DressedRendererCount is " + tl.DressedRendererCount);

            // Highlight added after On(): pulses on the MoistTissue material, Remove restores empty blocks.
            var hl = new OverlayHighlighter();
            Transform duct = view.Resolve("cystic_duct");
            hl.Add("t1", duct);
            hl.Tick();
            Chk(checks, notes, "highlight_after_on_pulses", HighlightVisible(duct, colors, snap, scratch), "no per-material _Color override under cystic_duct");
            hl.Remove("t1");
            Chk(checks, notes, "highlight_after_on_restored", BlocksEmpty(renderers, scratch, out why), why);
            hl.Dispose();
            Chk(checks, notes, "highlight_after_on_materials_kept", AllMoist(renderers), "a highlight changed the dressed materials");

            tl.Off();
            tl.Off(); // idempotent
            Chk(checks, notes, "tissue_off_materials_restored", SameMaterials(snap, out why), why);
            Chk(checks, notes, "tissue_off_dressed_count_zero", tl.DressedRendererCount == 0, "DressedRendererCount is " + tl.DressedRendererCount);
            Chk(checks, notes, "tissue_off_is_off", !tl.IsOn, "IsOn true after Off()");

            // Highlight added before On() and removed after: Off, Add, On, Refresh, Tick, Remove.
            var hl2 = new OverlayHighlighter();
            hl2.Add("t2", duct);
            hl2.Tick();
            tl.On();
            tl.Refresh();
            hl2.Tick();
            Chk(checks, notes, "highlight_before_on_pulses", HighlightVisible(duct, colors, snap, scratch), "highlight stopped pulsing after the material swap");
            Chk(checks, notes, "highlight_before_on_dressed", tl.DressedRendererCount > 0, "TissueLook did not dress while a highlight was active");
            hl2.Remove("t2");
            Chk(checks, notes, "highlight_before_on_restored", BlocksEmpty(renderers, scratch, out why), why);
            hl2.Dispose();
            tl.Off();
            Chk(checks, notes, "highlight_before_on_materials_restored", SameMaterials(snap, out why), why);

            await Frames(2); // Destroy is deferred to the end of the frame
            Chk(checks, notes, "tissue_off_no_leaked_materials", CountMaterialsWithShader("SurgSim/MoistTissue") == 0,
                CountMaterialsWithShader("SurgSim/MoistTissue") + " MoistTissue materials still alive");
        }
        else
        {
            Chk(checks, notes, "tissue_fallback_left_materials", SameMaterials(snap, out why), why);
            Chk(checks, notes, "tissue_fallback_not_on", !tl.IsOn, "IsOn true without a shader");
            tl.Off();
        }
    }
    catch (System.Exception e) { Chk(checks, notes, "tissue_no_exception", false, e.ToString()); try { if (tl != null) tl.Off(); } catch (System.Exception) { } }
}

// ---- Case switch: a newly shown case is dressed by the polling loop ----
if (caseOk && tl != null && tl.ShaderAvailable)
{
    try
    {
        tl.On();
        string next = System.Array.IndexOf(CaseLoader.ListCases(), "case_002") >= 0 ? "case_002" : "case_001";
        notes.Add("case switch target: " + next);
        bool ok2 = await view.Show(next);
        Chk(checks, notes, "switch_case_loaded", ok2, "Show(" + next + ") returned false");
        if (ok2)
        {
            await Hold(1.2f); // TissueLook polls every 0.5 s
            List<Renderer> rs2 = CaseRenderers(view.Current);
            bool allMoist = rs2.Count > 0;
            foreach (Renderer r in rs2)
                foreach (Material m in r.sharedMaterials)
                    if (m == null || m.shader == null || m.shader.name != "SurgSim/MoistTissue") allMoist = false;
            Chk(checks, notes, "switch_case_dressed_automatically", allMoist, "renderers of " + next + " were not dressed within 1.2 s");
            tl.Off();
            bool back = true;
            foreach (Renderer r in rs2)
                foreach (Material m in r.sharedMaterials)
                {
                    AnatomyStructure st = Owner(r);
                    if (m == null || (m.shader != null && m.shader.name == "SurgSim/MoistTissue") || st == null || m.name != "Anatomy_" + st.Id) back = false;
                }
            Chk(checks, notes, "switch_case_off_restored", back, "materials of " + next + " are not CaseLoader's Anatomy_<id> after Off()");
        }
        else tl.Off();
    }
    catch (System.Exception e) { Chk(checks, notes, "switch_no_exception", false, e.ToString()); try { tl.Off(); } catch (System.Exception) { } }

    // Back to case_001 with a fresh snapshot for the remaining sections.
    try
    {
        caseOk = await view.Show("case_001");
        Chk(checks, notes, "case_001_reloaded", caseOk, "Show(case_001) returned false the second time");
        if (caseOk)
        {
            renderers = CaseRenderers(view.Current);
            snap = SnapMaterials(renderers);
            colors = SnapColors(renderers);
        }
    }
    catch (System.Exception e) { Chk(checks, notes, "reload_no_exception", false, e.ToString()); caseOk = false; }
}

// ---- ScopeView ----
Camera cam = Camera.main; // what ScopeView and ScopeLight resolve
if (cam == null && view != null) cam = view.Cam;
if (cam == null && Camera.allCamerasCount > 0) cam = Camera.allCameras[0];
ScopeView sv = null;
if (caseOk && cam != null)
{
    RenderTexture rt = null;
    Texture2D tex = null;
    try
    {
        // Pure geometry, mirrors the shader.
        float aspect = 320f / 180f;
        Chk(checks, notes, "scope_darkness_centre_zero", ScopeView.Darkness(new Vector2(0.5f, 0.5f), aspect, 1.15f, 1.70f, 0.85f) == 0f, "darkness at the centre is not 0");
        Chk(checks, notes, "scope_darkness_top_edge_zero", ScopeView.Darkness(new Vector2(0.5f, 1f), aspect, 1.15f, 1.70f, 0.85f) == 0f, "darkness at r = 1 (top centre) is not 0");
        Chk(checks, notes, "scope_darkness_inner_radius_zero", ScopeView.Darkness(new Vector2(0.5f, 0.5f + 1.15f * 0.5f), aspect, 1.15f, 1.70f, 0.85f) <= 1e-6f, "darkness at r = 1.15 is not 0");
        float dCorner = ScopeView.Darkness(new Vector2(2.5f / 320f, 2.5f / 180f), aspect, 1.15f, 1.70f, 0.85f);
        Chk(checks, notes, "scope_darkness_corner_dark", dCorner > 0.5f && dCorner <= 0.85f + 1e-6f, "corner darkness " + F(dCorner) + ", want (0.5, 0.85]");

        sv = ScopeView.Ensure();
        Chk(checks, notes, "scope_ensure_not_on", sv != null && !sv.IsOn, "Ensure() must not turn the effect on");
        Chk(checks, notes, "scope_instance_set", sv != null && ReferenceEquals(ScopeView.Instance, sv), "Instance is not the Ensure() result");
        Chk(checks, notes, "scope_defaults", Near(sv.InnerRadius, 1.15f) && Near(sv.OuterRadius, 1.70f) && Near(sv.MaxDarkness, 0.85f),
            "defaults are " + F(sv.InnerRadius) + "/" + F(sv.OuterRadius) + "/" + F(sv.MaxDarkness));

        rt = new RenderTexture(320, 180, 24);
        tex = new Texture2D(320, 180, TextureFormat.RGBA32, false);
        int vignetteMatsBefore = CountMaterialsWithShader("Hidden/SurgSim/ScopeVignette");

        Grab(cam, rt, tex);
        Color offCentre = tex.GetPixel(160, 90), offTop = tex.GetPixel(160, 170), offCorner = tex.GetPixel(2, 2);

        sv.On();
        await Frames(2); // LateUpdate attaches the blit to the camera
        Chk(checks, notes, "scope_shader_available", sv.ShaderAvailable, "ScopeVignette shader missing or unsupported");
        if (sv.ShaderAvailable)
        {
            Chk(checks, notes, "scope_is_on", sv.IsOn, "IsOn false after On()");
            Chk(checks, notes, "scope_target_camera", sv.TargetCamera == cam, "TargetCamera is " + (sv.TargetCamera != null ? sv.TargetCamera.name : "null"));
            ScopeViewBlit blit = cam.GetComponent<ScopeViewBlit>();
            Chk(checks, notes, "scope_blit_attached", blit != null && blit.enabled, "no enabled ScopeViewBlit on the camera");
            sv.On(); // idempotent
            await Frames(1);

            Grab(cam, rt, tex);
            Color onCentre = tex.GetPixel(160, 90), onTop = tex.GetPixel(160, 170), onCorner = tex.GetPixel(2, 2);
            Chk(checks, notes, "scope_centre_untouched", MaxDiff(onCentre, offCentre) <= 2f / 255f, "centre " + onCentre + " vs " + offCentre);
            Chk(checks, notes, "scope_top_centre_untouched", MaxDiff(onTop, offTop) <= 2f / 255f, "pixel (160,170) " + onTop + " vs " + offTop);
            Chk(checks, notes, "scope_corner_not_brighter", Luma(onCorner) <= Luma(offCorner) + 1f / 255f, "corner " + onCorner + " vs " + offCorner);
            notes.Add("scope corner luma off " + F(Luma(offCorner)) + " on " + F(Luma(onCorner)));

            sv.Off();
            sv.Off(); // idempotent
            await Frames(2);
            ScopeViewBlit blitAfter = cam.GetComponent<ScopeViewBlit>();
            Chk(checks, notes, "scope_off_blit_removed", blitAfter == null || !blitAfter.enabled, "ScopeViewBlit still enabled after Off()");
            Chk(checks, notes, "scope_off_material_destroyed", CountMaterialsWithShader("Hidden/SurgSim/ScopeVignette") <= vignetteMatsBefore,
                "vignette materials " + CountMaterialsWithShader("Hidden/SurgSim/ScopeVignette") + ", before " + vignetteMatsBefore);
            Chk(checks, notes, "scope_off_is_off", !sv.IsOn, "IsOn true after Off()");
            Grab(cam, rt, tex);
            Chk(checks, notes, "scope_off_corner_back", MaxDiff(tex.GetPixel(2, 2), offCorner) <= 2f / 255f, "corner did not return to the off value");
        }
        else
        {
            Chk(checks, notes, "scope_fallback_not_on", !sv.IsOn, "IsOn true without a shader");
            sv.Off();
        }
    }
    catch (System.Exception e) { Chk(checks, notes, "scope_no_exception", false, e.ToString()); try { if (sv != null) sv.Off(); } catch (System.Exception) { } }
    finally
    {
        if (cam != null) cam.targetTexture = null;
        if (rt != null) { rt.Release(); UnityEngine.Object.Destroy(rt); }
        if (tex != null) UnityEngine.Object.Destroy(tex);
    }
}
else if (caseOk) Chk(checks, notes, "camera_found", false, "no camera");

// ---- ScopeLight ----
ScopeLight sl = null;
if (caseOk && cam != null)
{
    try
    {
        Color ambient = RenderSettings.ambientLight;
        List<Light> dirs = DirectionalLights();
        Dictionary<Light, float> intensities = SnapIntensities(dirs);
        notes.Add("directional lights: " + dirs.Count);

        sl = ScopeLight.Ensure();
        Chk(checks, notes, "light_ensure_not_on", sl != null && !sl.IsOn, "Ensure() must not turn the effect on");
        Chk(checks, notes, "light_instance_set", sl != null && ReferenceEquals(ScopeLight.Instance, sl), "Instance is not the Ensure() result");
        sl.On();
        sl.On(); // idempotent
        await Frames(2);
        Chk(checks, notes, "light_is_on", sl.IsOn, "IsOn false after On()");
        Light spot = sl.SpotLight;
        Chk(checks, notes, "light_spot_exists", spot != null && spot.type == LightType.Spot, "SpotLight null or not a spot light");
        if (spot != null)
        {
            float dist = (spot.transform.position - cam.transform.position).magnitude;
            float dot = Vector3.Dot(spot.transform.forward, cam.transform.forward);
            Chk(checks, notes, "light_follows_camera_position", dist <= 0.001f, "spot is " + F(dist) + " m from the camera");
            Chk(checks, notes, "light_follows_camera_direction", dot > 0.999f, "forward dot " + F(dot));
        }
        Color a = RenderSettings.ambientLight;
        float s = sl.AmbientScale;
        Chk(checks, notes, "light_ambient_scaled", Mathf.Abs(a.r - ambient.r * s) < 1e-3f && Mathf.Abs(a.g - ambient.g * s) < 1e-3f && Mathf.Abs(a.b - ambient.b * s) < 1e-3f,
            "ambient " + a + ", want " + ambient + " x " + F(s));
        bool keyScaled = true;
        foreach (KeyValuePair<Light, float> kv in intensities)
            if (kv.Key != null && Mathf.Abs(kv.Key.intensity - kv.Value * sl.KeyLightScale) > 1e-3f) keyScaled = false;
        Chk(checks, notes, "light_key_scaled", keyScaled, "a directional light is not at KeyLightScale x its intensity");

        sl.Off();
        sl.Off(); // idempotent
        await Frames(1);
        Chk(checks, notes, "light_off_restored", LightsRestored(intensities, ambient, out why), why);
        Chk(checks, notes, "light_off_spot_null", sl.SpotLight == null, "SpotLight still set after Off()");
        Chk(checks, notes, "light_off_is_off", !sl.IsOn, "IsOn true after Off()");
    }
    catch (System.Exception e) { Chk(checks, notes, "light_no_exception", false, e.ToString()); try { if (sl != null) sl.Off(); } catch (System.Exception) { } }
}

// ---- All three together, then all off ----
if (caseOk && cam != null && tl != null && sv != null && sl != null)
{
    try
    {
        Color ambient = RenderSettings.ambientLight;
        Dictionary<Light, float> intensities = SnapIntensities(DirectionalLights());
        tl.On(); sv.On(); sl.On();
        tl.Refresh();
        await Frames(3);
        Chk(checks, notes, "all_on_no_error_shader", !AnyErrorShader(renderers), "a renderer uses Hidden/InternalErrorShader");
        Chk(checks, notes, "all_on_states", tl.IsOn == tl.ShaderAvailable && sv.IsOn == sv.ShaderAvailable && sl.IsOn,
            "IsOn tissue " + tl.IsOn + " scope " + sv.IsOn + " light " + sl.IsOn);
        sl.Off(); sv.Off(); tl.Off();
        await Frames(2);
        Chk(checks, notes, "all_off_materials_restored", SameMaterials(snap, out why), why);
        Chk(checks, notes, "all_off_blocks_empty", BlocksEmpty(renderers, scratch, out why), why);
        Chk(checks, notes, "all_off_lights_restored", LightsRestored(intensities, ambient, out why), why);
        ScopeViewBlit blit = cam.GetComponent<ScopeViewBlit>();
        Chk(checks, notes, "all_off_blit_removed", blit == null || !blit.enabled, "ScopeViewBlit still enabled");
        Chk(checks, notes, "all_off_no_leaked_materials", CountMaterialsWithShader("SurgSim/MoistTissue") == 0, "MoistTissue materials still alive");
    }
    catch (System.Exception e)
    {
        Chk(checks, notes, "all_no_exception", false, e.ToString());
        try { sl.Off(); sv.Off(); tl.Off(); } catch (System.Exception) { }
    }
}

// ---- Back to the peg board ----
try { if (view != null) await view.Show(null); }
catch (System.Exception e) { Chk(checks, notes, "show_null_no_exception", false, e.ToString()); }

Application.logMessageReceived -= onLog;
Chk(checks, notes, "no_error_logs", errorCount == 0, errorCount + " error/exception/assert logs");

bool pass = checks.Count > 0;
foreach (KeyValuePair<string, bool> kv in checks) if (!kv.Value) pass = false;

var sb = new StringBuilder("{\"pass\":" + (pass ? "true" : "false") + ",\"checks\":{");
for (int i = 0; i < checks.Count; i++)
    sb.Append(i > 0 ? "," : "").Append("\"" + Esc(checks[i].Key) + "\":" + (checks[i].Value ? "true" : "false"));
sb.Append("},\"errors\":" + errorCount + ",\"first_errors\":[");
for (int i = 0; i < firstErrors.Count; i++) sb.Append(i > 0 ? "," : "").Append("\"" + Esc(firstErrors[i]) + "\"");
sb.Append("],\"notes\":[");
for (int i = 0; i < notes.Count; i++) sb.Append(i > 0 ? "," : "").Append("\"" + Esc(notes[i]) + "\"");
sb.Append("]}");
return sb.ToString();
