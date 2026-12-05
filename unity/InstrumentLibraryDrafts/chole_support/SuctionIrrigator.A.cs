// SuctionIrrigator: laparoscopic suction-irrigation probe (instrument library, owner B).
//
// Real instrument: a straight, rigid 5 mm x 33 cm hollow cannula with a blunt open end and 8 to 12
// small side (sump) holes in the last 1 cm, on a valve handle whose spring-return pistons let fluid
// flow only while pressed. Used to clear blood and spilled bile, to irrigate, and as a blunt probe or
// retractor. It does not cut, clip or grasp.
// Tasks: chole_cvs support instrument (keeps the hepatocystic triangle visible while it is dissected,
// irrigates the gallbladder fossa) and free anatomy exploration. Not tied to any step: step_complete
// belongs to the task controller. Not used in fls_peg_transfer or fls_pattern_cut.
// Tool ID: "suction_irrigator" (LibraryIds.SuctionIrrigator). PROPOSED, not on the AGENTS.md 2.3 list:
// needs owner approval (a contract change). Until then TelemetryHub.RegisterTool refuses it and
// InstrumentRack will not equip it, so it writes no pose lines. Never map it to an existing ID.
// Action input (left mouse or Space on desktop, trigger in VR): hold = flow, release = flow stops at
// once, like the spring-return valve. Default mode is suction. A second press within 0.3 s of the
// first toggles irrigation mode, which stays latched until toggled back or ResetTool; double-tap and
// hold irrigates straight away. VR input must call Press() on the trigger's rising edge AND set
// ActionHeld every frame, or the double tap never fires. Desktop rack key suggestion: U (unused today);
// the main B session decides when it registers the tool.
// Events: none written by this class. critical_contact:<structure_id> comes from InstrumentBase, once
// per tip-probe contact entry with a critical structure while a task runs. Jaw stays 0, force null.
// No fluid simulation: the stream is a visual only, has no collider and never extends contact.
// SuctionSeconds is a local readout, not telemetry: it cannot be rebuilt from the .jsonl, so it must
// not be shown as a scored metric (AGENTS.md 2.6).
// Sources:
//   https://accessgudid.nlm.nih.gov/devices/00801741065392 (5 mm x 33 cm probe tip with holes)
//   https://intechopen.com/chapters/60942 (side holes, clogging by fat)
//   https://patents.google.com/patent/US5364341 (irrigation/aspiration valve and probe)
// Training only, not for clinical use.

using UnityEngine;
using UnityEngine.Rendering;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Suction-irrigator (proposed tool ID "suction_irrigator"). Hold the action input to suction;
    /// a double press within <see cref="DoubleTapWindow"/> toggles irrigation mode, then holding
    /// irrigates. Writes no events; critical_contact comes from InstrumentBase. Jaw is always 0.
    /// </summary>
    public class SuctionIrrigator : InstrumentBase
    {
        /// <summary>Second press within this many seconds of the first toggles irrigation mode.</summary>
        public const float DoubleTapWindow = 0.3f;

        // ---- real dimensions, meters (see header sources) ----
        // Working end drawn as the perforated distal cannula; base shaft 0.30 + 0.030 = 0.33 m, the real length.
        const float CannulaLength = 0.030f;
        const float CannulaDiameter = 0.005f;   // sourced: 5 mm instrument
        const float LumenDiameter = 0.0038f;    // inferred, about 4 mm inner diameter
        const float HoleDiameter = 0.0010f;     // inferred; do not go below ~0.8 mm or the holes shimmer
        const float HoleProud = 0.0001f;        // each hole disc sits 0.1 mm proud of the surface
        const float HoleRingNear = -0.003f;     // two staggered rings of 4 in the distal 10 mm (8 to 12 sourced)
        const float HoleRingFar = -0.007f;
        const float LumenDepth = 0.001f;
        const float LumenProud = 0.00005f;      // 0.05 mm in front of the rim, so it cannot z-fight
        const float BandDiameter = 0.0053f;
        const float BandWidth = 0.0012f;
        const float BandZ = -0.026f;

        // ---- stream visual (design values, not sourced) ----
        const float JetDiameter = 0.0022f;
        const float JetMaxLength = 0.025f;
        const float JetGrowSpeed = 0.25f;       // m/s while irrigating
        const float JetFallSpeed = 0.15f;       // m/s after release
        const float JetFlickerHz = 12f;
        const float JetFlicker = 0.10f;         // +-10 % of the diameter
        const float InflowDiameter = 0.0045f;
        const float InflowLongest = 0.006f;
        const float InflowShortest = 0.003f;
        const float InflowHz = 6f;
        const float StreamGap = 0.0002f;        // stream starts just in front of the open end
        const float StreamMinLength = 0.0005f;  // shorter than this: renderer off (never zero scale)

        static readonly Color DarkColor = new Color(0.03f, 0.03f, 0.03f);
        static readonly Color BandSuctionColor = new Color(0.35f, 0.35f, 0.38f);
        static readonly Color BandIrrigationColor = new Color(0.2f, 0.5f, 1.0f);
        static readonly Color JetColor = new Color(0.80f, 0.92f, 1.0f, 0.35f);
        static readonly Color InflowColor = new Color(0.55f, 0.10f, 0.07f, 0.30f);
        // Last resort when no alpha-blended shader exists: opaque and lighter.
        static readonly Color JetOpaqueColor = new Color(0.85f, 0.94f, 1.0f, 1f);
        static readonly Color InflowOpaqueColor = new Color(0.80f, 0.45f, 0.42f, 1f);
        // Euler(90, 0, 0): lays a Unity cylinder (height along local Y) along +Z. Literal, so the static
        // initializer makes no engine call.
        static readonly Quaternion AlongZ = new Quaternion(0.70710678f, 0f, 0f, 0.70710678f);

        const string HelpSuction = "hold LMB/Space: suction | double-tap: irrigate mode";
        const string HelpIrrigation = "hold: irrigate | double-tap: back to suction";

        enum StreamLook { None, Jet, Inflow }

        // Shared by every instance: two materials for the whole app, so nothing leaks when a tool is
        // destroyed (a subclass must not declare OnDestroy, it would hide InstrumentBase's).
        static Shader s_streamShader;
        static bool s_shaderLookedUp;
        static bool s_shaderIsStandardFade;
        static Material s_jetMaterial;
        static Material s_inflowMaterial;

        public override string ToolId { get { return LibraryIds.SuctionIrrigator; } }
        public override string DisplayName { get { return "suction-irrigator"; } }
        public override string ActionHelp { get { return IrrigationMode ? HelpIrrigation : HelpSuction; } }
        protected override float TipLength { get { return CannulaLength; } }
        // Open end, rim, 1.5 mm in front of the tip and back to the first ring of side holes.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.0015f); } }
        protected override float ProbeRadius { get { return 0.0030f; } }
        // Jaw and Tint are not overridden: no jaws, and the base contact colour stays on the cannula.

        /// <summary>Latched valve mode: false = suction (default), true = irrigation. Reset by ResetTool.</summary>
        public bool IrrigationMode { get; private set; }
        /// <summary>Suction is flowing this frame.</summary>
        public bool Suctioning { get { return Built && isActiveAndEnabled && ActionHeld && !IrrigationMode; } }
        /// <summary>Irrigation is flowing this frame.</summary>
        public bool Irrigating { get { return Built && isActiveAndEnabled && ActionHeld && IrrigationMode; } }
        /// <summary>
        /// Scaled seconds of suction in the current telemetry session (or since the tool was made, before
        /// any session). Survives task_end for the debrief; reset when a new session starts. Not telemetry,
        /// not a scored metric.
        /// </summary>
        public float SuctionSeconds { get; private set; }

        float _lastPress = float.NegativeInfinity; // unscaled time of the first press of a possible pair
        float _firstTapSuction;                    // suction counted since that press, taken back on a toggle
        string _sessionId;
        float _streamLen;                          // current jet length, meters
        StreamLook _look = StreamLook.None;
        int _bandState = -1;                       // -1 unknown, 0 suction, 1 irrigation
        Renderer _stream;
        Transform _streamTf;
        Material _streamOwnMaterial;               // the stream's own opaque material, last-resort look
        Renderer _band;

        /// <summary>Zeroes SuctionSeconds now (for example from a debrief screen).</summary>
        public void ResetCounters()
        {
            SuctionSeconds = 0f;
            _firstTapSuction = 0f;
        }

        protected override void BuildTip(Transform parent, Color color)
        {
            // Cannula: open-ended 5 mm tube from z = -0.030 to the tip. Tinted by the base each frame.
            GameObject cannula = MakeTipPart(PrimitiveType.Cylinder, "Cannula", parent, color);
            cannula.transform.localRotation = AlongZ;
            cannula.transform.localScale = new Vector3(CannulaDiameter, CannulaLength * 0.5f, CannulaDiameter);
            cannula.transform.localPosition = new Vector3(0f, 0f, -CannulaLength * 0.5f);

            // Lumen: a dark disc whose front face sits just proud of the rim, so the end reads as open.
            GameObject lumen = MakePart(PrimitiveType.Cylinder, "Lumen", parent, DarkColor);
            lumen.transform.localRotation = AlongZ;
            lumen.transform.localScale = new Vector3(LumenDiameter, LumenDepth * 0.5f, LumenDiameter);
            lumen.transform.localPosition = new Vector3(0f, 0f, LumenProud - LumenDepth * 0.5f);

            // Side (sump) holes: 8 dark discs tangent to the surface, two rings of 4 staggered by 45 degrees.
            float surface = CannulaDiameter * 0.5f;
            for (int i = 0; i < 8; i++)
            {
                bool near = i < 4;
                float theta = (i % 4) * 90f + (near ? 0f : 45f);
                Quaternion q = Quaternion.AngleAxis(theta, Vector3.forward);
                GameObject hole = MakePart(PrimitiveType.Cylinder, "SideHole" + i, parent, DarkColor);
                hole.transform.localRotation = q; // the disc's local Y points radially out
                hole.transform.localScale = new Vector3(HoleDiameter, HoleProud, HoleDiameter);
                hole.transform.localPosition = q * Vector3.up * surface + new Vector3(0f, 0f, near ? HoleRingNear : HoleRingFar);
            }

            // Mode band near the shaft joint: grey = suction, blue = irrigation.
            GameObject band = MakePart(PrimitiveType.Cylinder, "ModeBand", parent, BandSuctionColor);
            band.transform.localRotation = AlongZ;
            band.transform.localScale = new Vector3(BandDiameter, BandWidth * 0.5f, BandDiameter);
            band.transform.localPosition = new Vector3(0f, 0f, BandZ);
            _band = band.GetComponent<Renderer>();

            // Stream: parented to the tool, not the visual root, so it survives SetVisual(model). A plain
            // part, not a tip part, because the base writes an opaque tint into tip parts every frame.
            GameObject stream = MakePart(PrimitiveType.Cylinder, "Stream", transform, JetOpaqueColor);
            _streamTf = stream.transform;
            _streamTf.localRotation = AlongZ;
            _streamTf.localScale = new Vector3(JetDiameter, StreamMinLength * 0.5f, JetDiameter);
            _streamTf.localPosition = new Vector3(0f, 0f, StreamMinLength * 0.5f + StreamGap);
            _stream = stream.GetComponent<Renderer>();
            _stream.shadowCastingMode = ShadowCastingMode.Off;
            _stream.receiveShadows = false;
            _streamOwnMaterial = _stream.sharedMaterial; // per-renderer instance made by MakePart
            _stream.enabled = false;
            _look = StreamLook.None;

            _bandState = -1;
            ShowMode();
        }

        public override void Press()
        {
            if (!Built || !isActiveAndEnabled) return;
            // Unscaled: an overlay pause holds timeScale at 0, which would make any two presses a pair.
            float now = Time.unscaledTime;
            if (now - _lastPress <= DoubleTapWindow)
            {
                IrrigationMode = !IrrigationMode;
                // The first tap of the pair gave a short suction blip; take it back out of the count.
                SuctionSeconds = Mathf.Max(0f, SuctionSeconds - _firstTapSuction);
                _lastPress = float.NegativeInfinity; // a triple tap toggles once, not twice
                _firstTapSuction = 0f;
            }
            else
            {
                _lastPress = now;
                _firstTapSuction = 0f;
            }
        }

        protected override void Tick()
        {
            // New telemetry session: start the count again. Only on a new non-null ID, so the value
            // survives task_end for the debrief.
            TelemetryHub hub = TelemetryHub.Instance;
            string sid = hub != null ? hub.SessionId : null;
            if (sid != null && sid != _sessionId)
            {
                _sessionId = sid;
                SuctionSeconds = 0f;
                _firstTapSuction = 0f;
            }

            bool suction = Suctioning;
            if (suction)
            {
                float dt = Time.deltaTime; // scaled on purpose: does not grow during an overlay pause
                SuctionSeconds += dt;
                if (Time.unscaledTime - _lastPress <= DoubleTapWindow) _firstTapSuction += dt;
            }

            ShowMode();
            UpdateStream(suction, Irrigating);
        }

        protected override void OnReset()
        {
            // SuctionSeconds is NOT reset here: ResetTool runs on every rack swap and on R.
            IrrigationMode = false;
            _lastPress = float.NegativeInfinity;
            _firstTapSuction = 0f;
            _streamLen = 0f;
            if (_stream != null) _stream.enabled = false;
            _bandState = -1;
            ShowMode();
        }

        void ShowMode()
        {
            int state = IrrigationMode ? 1 : 0;
            if (state == _bandState) return;
            _bandState = state;
            // SetVisual(model) destroys the visual root, band included; the stream colour still shows the mode.
            if (_band != null) _band.sharedMaterial.color = IrrigationMode ? BandIrrigationColor : BandSuctionColor;
        }

        void UpdateStream(bool suction, bool irrigate)
        {
            if (_stream == null) return;
            float now = Time.unscaledTime; // visuals run on unscaled time, like the library jaws
            float length, diameter;
            StreamLook look;

            if (suction)
            {
                // Inflow drawn in at the open end: a sawtooth from long to short reads as drawing in.
                _streamLen = 0f; // a jet left over from irrigation mode stops when suction takes over
                float phase = now * InflowHz;
                phase -= Mathf.Floor(phase);
                length = Mathf.Lerp(InflowLongest, InflowShortest, phase);
                diameter = InflowDiameter;
                look = StreamLook.Inflow;
            }
            else
            {
                // Irrigation jet: grows while held, falls back after release, and stops at the first
                // surface in front of the tip instead of passing through tissue. Suction stops at once.
                if (irrigate || _streamLen > 0f)
                {
                    float reach = JetReach();
                    if (_streamLen > reach) _streamLen = reach;
                    float target = irrigate ? reach : 0f;
                    float speed = irrigate ? JetGrowSpeed : JetFallSpeed;
                    _streamLen = Mathf.MoveTowards(_streamLen, target, Time.unscaledDeltaTime * speed);
                }
                length = _streamLen;
                diameter = JetDiameter * (1f + JetFlicker * Mathf.Sin(now * (2f * Mathf.PI * JetFlickerHz)));
                look = StreamLook.Jet;
            }

            if (length < StreamMinLength)
            {
                if (_stream.enabled) _stream.enabled = false;
                return;
            }

            SetLook(look);
            _streamTf.localRotation = AlongZ;
            _streamTf.localScale = new Vector3(diameter, length * 0.5f, diameter);
            _streamTf.localPosition = new Vector3(0f, 0f, length * 0.5f + StreamGap);
            if (!_stream.enabled) _stream.enabled = true;
        }

        /// <summary>Free length in front of the open end, up to the jet's full length. Visual only.</summary>
        float JetReach()
        {
            Vector3 dir = transform.forward;
            Vector3 origin = transform.position + dir * StreamGap;
            RaycastHit hit;
            if (Physics.Raycast(origin, dir, out hit, JetMaxLength, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && !hit.collider.transform.IsChildOf(transform)) // own part colliders linger until the end of the build frame
                return hit.distance;
            return JetMaxLength;
        }

        void SetLook(StreamLook look)
        {
            if (look == _look) return;
            _look = look;
            bool jet = look == StreamLook.Jet;
            Material m = jet
                ? StreamMaterial(ref s_jetMaterial, JetColor, "SuctionIrrigatorJet (runtime)")
                : StreamMaterial(ref s_inflowMaterial, InflowColor, "SuctionIrrigatorInflow (runtime)");
            if (m != null)
            {
                _stream.sharedMaterial = m;
            }
            else if (_streamOwnMaterial != null)
            {
                _stream.sharedMaterial = _streamOwnMaterial;
                _streamOwnMaterial.color = jet ? JetOpaqueColor : InflowOpaqueColor;
            }
        }

        /// <summary>
        /// Translucent unlit material for the stream, made once and shared. Built-in render pipeline:
        /// Sprites/Default first (alpha-blended, ZWrite off, normally always included in builds), then
        /// Standard in Fade mode (its _ALPHABLEND_ON variant may be stripped from a player build), else
        /// null and the caller falls back to an opaque, lighter colour.
        /// </summary>
        static Material StreamMaterial(ref Material cache, Color color, string materialName)
        {
            if (cache != null) return cache;
            if (!s_shaderLookedUp)
            {
                s_shaderLookedUp = true;
                Shader sh = Shader.Find("Sprites/Default");
                if (sh != null && sh.isSupported)
                {
                    s_streamShader = sh;
                }
                else
                {
                    sh = Shader.Find("Standard");
                    if (sh != null && sh.isSupported) { s_streamShader = sh; s_shaderIsStandardFade = true; }
                }
            }
            if (s_streamShader == null) return null;

            var m = new Material(s_streamShader);
            m.name = materialName;
            if (s_shaderIsStandardFade)
            {
                m.SetFloat("_Mode", 2f); // Fade
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.DisableKeyword("_ALPHATEST_ON");
                m.EnableKeyword("_ALPHABLEND_ON");
                m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            m.color = color;
            cache = m;
            return m;
        }
    }
}
