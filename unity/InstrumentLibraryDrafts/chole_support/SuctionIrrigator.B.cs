// SuctionIrrigator: laparoscopic suction-irrigator probe.
//
// Real instrument: a straight, rigid 5 mm x 33 cm hollow cannula with a blunt open end, a ring of
// small side (sump) holes in the last centimetre, and a spring-return valve handle. Flow runs only
// while a piston is held. Surgeons also use it as a blunt probe and retractor. It does not cut,
// clip or grasp.
//
// Tasks: chole_cvs as a support instrument (clear blood and bile so the hepatocystic triangle can be
// seen, irrigate the gallbladder fossa). Not tied to any step: step_complete belongs to the task
// controller. Also free play / anatomy exploration. Not used in fls_peg_transfer or fls_pattern_cut.
//
// Tool ID: "suction_irrigator" (LibraryIds.SuctionIrrigator). PROPOSED, needs owner approval
// (contract change to AGENTS.md 2.3, the validator and C's scorer). Until then
// TelemetryHub.RegisterTool refuses it and InstrumentRack skips it, so it writes no pose lines.
// Never map it to an existing ID: the scorer would read it as that tool.
// Desktop rack key suggestion: KeyCode.U (the main B session decides).
//
// Action input (left mouse or Space on desktop; VR trigger):
//   - Hold: suction (default mode) or irrigation (irrigation mode). Release stops flow at once,
//     like a spring-return valve.
//   - Double press (second press within 0.3 s): toggles irrigation mode. The mode is latched and
//     shown by a blue band on the cannula. Double-tap-and-hold irrigates straight away.
//   - VR input must call Press() on the trigger's rising edge AND set ActionHeld every frame,
//     otherwise the double press never fires.
//
// Events: none written by this class (no LogEvent, no LogCut). critical_contact:<structure_id> is
// written only by InstrumentBase, once per tip-probe entry with a critical structure while a task
// runs. Jaw stays 0 (no jaws). Contact is the base tip probe; suction gives no extra reach or pull.
// There is no fluid simulation: suction and irrigation are visual only.
// SuctionSeconds is NOT in telemetry, cannot be rebuilt from the .jsonl, and must not be shown as a
// scored metric (AGENTS.md 2.6).
//
// Sources:
//   https://accessgudid.nlm.nih.gov/devices/00801741065392 (5 mm x 33 cm probe tip with holes)
//   https://intechopen.com/chapters/60942 (irrigation-suction instruments, side holes, clogging)
//   https://patents.google.com/patent/US5364341 (irrigation/aspiration valve and probe)
//
// Training only, not for clinical use.

using UnityEngine;
using UnityEngine.Rendering;

namespace SurgSim.InstrumentLibrary
{
    public class SuctionIrrigator : InstrumentBase
    {
        /// <summary>Second press within this many seconds (unscaled) toggles irrigation mode.</summary>
        public const float DoubleTapWindow = 0.3f;

        // ---- dimensions, meters ----
        const float CannulaLength = 0.030f;       // base shaft 0.30 + 0.030 = 0.33 m working length
        const float CannulaDiameter = 0.005f;
        const float LumenDiameter = 0.0038f;
        const float HoleDiameter = 0.0010f;
        const float HoleRingNear = -0.003f;
        const float HoleRingFar = -0.007f;

        // ---- stream look (design choices, not sourced) ----
        const float JetWidth = 0.0022f;
        const float JetMaxLength = 0.025f;
        const float JetGrowSpeed = 0.25f;         // m/s
        const float JetFallSpeed = 0.15f;         // m/s after release
        const float JetFlickerHz = 12f;
        const float SuckWidth = 0.0045f;
        const float SuckLongest = 0.006f;
        const float SuckShortest = 0.003f;
        const float SuckHz = 6f;
        const float StreamMinLength = 0.0005f;    // below this the renderer is off (never zero scale)
        const float StreamGap = 0.0002f;          // stream starts just in front of the open end

        const string HelpSuction = "hold LMB/Space: suction | double-tap: irrigate mode";
        const string HelpIrrigate = "hold: irrigate | double-tap: back to suction";

        static readonly Color DarkColor = new Color(0.03f, 0.03f, 0.03f);
        static readonly Color BandSuctionColor = new Color(0.35f, 0.35f, 0.38f);
        static readonly Color BandIrrigateColor = new Color(0.2f, 0.5f, 1.0f);
        static readonly Color JetColor = new Color(0.80f, 0.92f, 1.0f, 0.35f);
        static readonly Color SuckColor = new Color(0.55f, 0.10f, 0.07f, 0.30f);
        // Used only if no transparent shader is available.
        static readonly Color JetColorOpaque = new Color(0.85f, 0.94f, 1.0f, 1f);
        static readonly Color SuckColorOpaque = new Color(0.75f, 0.35f, 0.32f, 1f);

        // Shared shader lookup: Sprites/Default (unlit, alpha-blended), else Standard in Fade mode.
        static Shader s_streamShader;
        static bool s_streamShaderIsStandard;
        static bool s_shaderLookedUp;

        public override string ToolId { get { return LibraryIds.SuctionIrrigator; } }
        public override string DisplayName { get { return "suction-irrigator"; } }
        public override string ActionHelp { get { return IrrigationMode ? HelpIrrigate : HelpSuction; } }
        protected override float TipLength { get { return CannulaLength; } }
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.0015f); } }
        protected override float ProbeRadius { get { return 0.0030f; } }

        /// <summary>Latched mode: holding the action input irrigates instead of suctioning.</summary>
        public bool IrrigationMode { get; private set; }
        /// <summary>Suction is flowing this frame.</summary>
        public bool Suctioning { get { return Built && isActiveAndEnabled && ActionHeld && !IrrigationMode; } }
        /// <summary>Irrigation is flowing this frame.</summary>
        public bool Irrigating { get { return Built && isActiveAndEnabled && ActionHeld && IrrigationMode; } }
        /// <summary>
        /// Seconds of suction in the current session (scaled time, so it does not grow during an
        /// overlay pause). Resets when TelemetryHub starts a new session or on ResetCounters.
        /// Not telemetry and not a scored metric.
        /// </summary>
        public float SuctionSeconds { get; private set; }

        float _lastPress = float.NegativeInfinity; // unscaled time of the last unpaired press
        float _firstTapSuction;                    // suction counted since that press, removed if it was a double tap
        string _sessionId;
        float _jetLength;
        int _streamKind = -1;                      // 0 off, 1 jet, 2 suction; -1 forces the first update
        bool _bandShowsIrrigation;
        bool _streamOpaque;
        Renderer _stream;                          // parented to this.transform, survives SetVisual
        Material _streamMat;
        Renderer _band;                            // under the visual root, destroyed by SetVisual

        /// <summary>Clears SuctionSeconds by hand (a new session also clears it).</summary>
        public void ResetCounters()
        {
            SuctionSeconds = 0f;
            _firstTapSuction = 0f;
        }

        public override void Press()
        {
            float now = Time.unscaledTime; // timeScale 0 during an overlay pause must not make every pair a double tap
            if (now - _lastPress <= DoubleTapWindow)
            {
                IrrigationMode = !IrrigationMode;
                // The first tap of the pair gave a short suction blip; take it back out.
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

        protected override void BuildTip(Transform parent, Color color)
        {
            Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f);

            // 1. Cannula (tinted by the base: yellow / red on contact).
            GameObject cannula = MakeTipPart(PrimitiveType.Cylinder, "Cannula", parent, color);
            cannula.transform.localRotation = alongZ;
            cannula.transform.localScale = new Vector3(CannulaDiameter, CannulaLength * 0.5f, CannulaDiameter);
            cannula.transform.localPosition = new Vector3(0f, 0f, -CannulaLength * 0.5f);

            // 2. Lumen disc: front face 0.05 mm proud of the rim so it cannot z-fight.
            GameObject lumen = MakePart(PrimitiveType.Cylinder, "Lumen", parent, DarkColor);
            lumen.transform.localRotation = alongZ;
            lumen.transform.localScale = new Vector3(LumenDiameter, 0.0005f, LumenDiameter);
            lumen.transform.localPosition = new Vector3(0f, 0f, -0.00045f);

            // 3. Side holes: 8 in two staggered rings, each 0.1 mm proud of the surface.
            float radius = CannulaDiameter * 0.5f;
            for (int i = 0; i < 8; i++)
            {
                bool near = i < 4;
                float theta = (i % 4) * 90f + (near ? 0f : 45f);
                Quaternion q = Quaternion.AngleAxis(theta, Vector3.forward);
                GameObject hole = MakePart(PrimitiveType.Cylinder, "SideHole" + i, parent, DarkColor);
                hole.transform.localRotation = q;
                hole.transform.localScale = new Vector3(HoleDiameter, 0.0001f, HoleDiameter);
                hole.transform.localPosition = q * Vector3.up * radius + new Vector3(0f, 0f, near ? HoleRingNear : HoleRingFar);
            }

            // 4. Mode band: grey in suction mode, blue in irrigation mode.
            GameObject band = MakePart(PrimitiveType.Cylinder, "ModeBand", parent, BandSuctionColor);
            band.transform.localRotation = alongZ;
            band.transform.localScale = new Vector3(0.0053f, 0.0006f, 0.0053f);
            band.transform.localPosition = new Vector3(0f, 0f, -0.026f);
            _band = band.GetComponent<Renderer>();
            _bandShowsIrrigation = false;

            // 5. Stream: on this.transform (not the visual root) so it survives SetVisual(model).
            //    MakePart, not MakeTipPart: the base would overwrite its alpha every frame.
            GameObject stream = MakePart(PrimitiveType.Cylinder, "Stream", transform, JetColor);
            _stream = stream.GetComponent<Renderer>();
            _stream.shadowCastingMode = ShadowCastingMode.Off;
            _stream.receiveShadows = false;
            _streamMat = _stream.material; // the per-instance material MakePart already created
            _streamOpaque = !MakeTransparent(_streamMat);
            stream.transform.localRotation = alongZ;
            stream.transform.localScale = new Vector3(JetWidth, 0.01f, JetWidth);
            stream.transform.localPosition = new Vector3(0f, 0f, 0.01f + StreamGap);
            _stream.enabled = false;
            _streamKind = 0;
        }

        protected override void Tick()
        {
            // Session counter: reset only on a new non-null session, so it survives task_end for the debrief.
            TelemetryHub hub = TelemetryHub.Instance;
            string sid = hub != null ? hub.SessionId : null;
            if (sid != null && sid != _sessionId)
            {
                _sessionId = sid;
                SuctionSeconds = 0f;
                _firstTapSuction = 0f;
            }

            bool suctioning = Suctioning;
            bool irrigating = Irrigating;
            if (suctioning)
            {
                float dt = Time.deltaTime; // 0 while an overlay pause holds timeScale at 0
                SuctionSeconds += dt;
                if (Time.unscaledTime - _lastPress <= DoubleTapWindow) _firstTapSuction += dt;
            }

            UpdateBand();
            UpdateStream(suctioning, irrigating);
        }

        protected override void OnReset()
        {
            // SuctionSeconds is kept: ResetTool runs on every rack swap and on R. New sessions reset it.
            IrrigationMode = false;
            _lastPress = float.NegativeInfinity;
            _firstTapSuction = 0f;
            _jetLength = 0f;
            SetStreamKind(0);
            UpdateBand();
        }

        void UpdateBand()
        {
            if (_band == null) return; // gone after SetVisual
            if (_bandShowsIrrigation == IrrigationMode) return;
            _bandShowsIrrigation = IrrigationMode;
            _band.material.color = IrrigationMode ? BandIrrigateColor : BandSuctionColor;
        }

        void UpdateStream(bool suctioning, bool irrigating)
        {
            if (_stream == null) return;
            float tU = Time.unscaledTime;

            if (suctioning)
            {
                _jetLength = 0f;
                // Sawtooth from longest to shortest, so it reads as drawing in.
                float len = Mathf.Lerp(SuckLongest, SuckShortest, Mathf.Repeat(tU * SuckHz, 1f));
                SetStreamKind(2);
                PlaceStream(SuckWidth, len);
                return;
            }

            // Jet grows while irrigating and falls back after release (water already in flight).
            float target = irrigating ? JetMaxLength : 0f;
            float speed = irrigating ? JetGrowSpeed : JetFallSpeed;
            _jetLength = Mathf.MoveTowards(_jetLength, target, speed * Time.unscaledDeltaTime);
            if (_jetLength < StreamMinLength)
            {
                SetStreamKind(0);
                return;
            }
            float width = JetWidth * (1f + 0.1f * Mathf.Sin(tU * (2f * Mathf.PI * JetFlickerHz)));
            SetStreamKind(1);
            PlaceStream(width, _jetLength);
        }

        void PlaceStream(float width, float length)
        {
            Transform t = _stream.transform;
            t.localRotation = Quaternion.Euler(90f, 0f, 0f);
            t.localScale = new Vector3(width, length * 0.5f, width);
            t.localPosition = new Vector3(0f, 0f, length * 0.5f + StreamGap);
        }

        void SetStreamKind(int kind)
        {
            if (_stream == null || kind == _streamKind) return;
            _streamKind = kind;
            _stream.enabled = kind != 0;
            if (kind == 0 || _streamMat == null) return;
            if (kind == 1) _streamMat.color = _streamOpaque ? JetColorOpaque : JetColor;
            else _streamMat.color = _streamOpaque ? SuckColorOpaque : SuckColor;
        }

        /// <summary>Switches the material to an alpha-blended shader. False if none was found (stays opaque).</summary>
        static bool MakeTransparent(Material m)
        {
            if (m == null) return false;
            if (!s_shaderLookedUp)
            {
                s_shaderLookedUp = true;
                s_streamShader = Shader.Find("Sprites/Default");
                s_streamShaderIsStandard = false;
                if (s_streamShader == null)
                {
                    s_streamShader = Shader.Find("Standard");
                    s_streamShaderIsStandard = s_streamShader != null;
                }
            }
            if (s_streamShader == null) return false;

            m.shader = s_streamShader;
            if (s_streamShaderIsStandard)
            {
                // Standard shader, Fade mode.
                m.SetFloat("_Mode", 2f);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.DisableKeyword("_ALPHATEST_ON");
                m.EnableKeyword("_ALPHABLEND_ON");
                m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            }
            m.renderQueue = (int)RenderQueue.Transparent;
            return true;
        }
    }
}
