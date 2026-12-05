// UltrasonicShears: 5 mm laparoscopic ultrasonic shears (seal and divide).
//
// Real instrument: pistol-grip ultrasonic shears, 5 mm shaft. The trigger swings a single clamp arm,
// which carries a white PTFE tissue pad, onto a fixed, coated, curved active blade. The blade is the
// far end of a titanium waveguide that vibrates lengthwise at about 55.5 kHz; friction heat turns
// protein into a sticky coagulum that seals the vessel and then divides it. Hand buttons pick a slower
// (vessels up to 5 mm), faster (small vessels) or extended sealing mode (up to 7 mm, energy only once
// the jaws are fully closed). The shaft rotates 360 degrees and does not articulate. Jaw/cut length
// about 14.6 mm, jaw width about 2.7 mm, tip aperture about 11 mm (one moving jaw: 45 degree opening).
//
// Use in training: chole_cvs, right-hand alternative to scissors for divide_artery (and possibly
// divide_duct; whether a seal counts as closure without clips is C's call in Contract 3). step_complete
// comes from task logic, never from this class. Not for fls_peg_transfer or fls_pattern_cut.
//
// Tool ID: "ultrasonic_shears" (LibraryIds.UltrasonicShears). PROPOSED, needs owner approval (a contract
// change: AGENTS.md 2.3, Ids, the validator, C's scorer). Until then TelemetryHub.RegisterTool refuses
// it (no pose lines) and this class writes no cut lines (gated on Ids.IsValidTool, so a cut is never
// written with the tool stripped). The gate opens by itself once the ID is on the list. The base class
// still writes critical_contact (tool stripped by the hub) for an unapproved ID: main B session's call.
//
// Action input (LMB or Space on desktop; trigger in VR) is the trigger and the activation button at once:
//   press while open    -> clamp closes; what is fully inside the jaws at that moment is the clamp set.
//   keep holding 1.0 s  -> if the clamp set is not empty and the jaws are fully closed: ACTIVE. The blade
//                          turns orange and every clamped structure still inside the jaws is sealed and
//                          divided (cut:<id>), once per structure per activation. Stays active while held.
//   release             -> energy stops, timer resets, the clamp stays closed (a tap = grasp, no energy).
//   press while closed  -> clamp opens. To fire again: open, close and hold (toggle-on-press cannot do the
//                          real "keep the jaws closed and reactivate").
//   hold on an empty clamp does nothing (on the real device that misuse damages the pad).
// While arming, the blade warms toward orange so the 1 s wait does not read as broken. After an
// activation the blade fades from warm to silver over 3 s (visual cue for "the blade is still hot";
// no event). VR input must edge-trigger Press with hysteresis (down > 0.7, up < 0.3), or trigger noise
// re-toggles the clamp mid-hold; ActionHeld = trigger > 0.3.
//
// Events written:
//   cut:<structure_id>  by this class only, through LogCut, on the frame the activation starts (and on
//                       later frames of the same activation if no task was running yet or the tube came
//                       back into the jaws), once per structure per activation, only while a task runs and
//                       only when the tool ID is approved. Re-clamping and firing on the same tube writes
//                       it again: the CutMade listener and scorer must tolerate repeats.
//   critical_contact:<structure_id> is written by InstrumentBase alone (probe sphere, once per contact
//                       entry). Dividing the duct or artery therefore gives critical_contact plus cut.
//   Nothing else: no step_complete, clip_placed, drop, task, overlay or talk events, no thermal events.
//
// Contact vs bite: contact uses the base sphere (centre 6 mm behind the tip, radius 3 mm). Cuts use a
// separate capsule along the closed jaw stack (radius 1.5 mm, 1 mm inset at both ends). Clamp set =
// sphere hits at closing AND capsule hits at closing; cut set = clamp set AND capsule hits now. The
// capsule keeps one bite from dividing both the duct and the artery where they run 5 mm apart, and a
// tube held only at the very tip, outside the sphere, is not sealed (the vessel must sit fully in the
// jaws). By default only MeshColliders (what CaseLoader gives anatomy) count for the bite, so a primitive
// collider parented under a tube (for example a clip) never makes the shears divide that tube. If
// structures ever get non-mesh colliders, set BiteMeshCollidersOnly false and exclude clips via BiteMask.
// Hiding the tool (OnDisable) drops the clamp set and any activation, so nothing fires from a stale clamp.
//
// Not modelled: back-cutting with the arm open, blade facing (ApplyPose has no roll, the blade always sits
// on local -Y), heat injury from a hot blade, blade damage on clips, power modes. 1.0 s is a sim
// compression, NOT a clinical seal time; all numbers here are tunable sim parameters.
//
// Sources:
//   https://fda.innolitics.com/device/K161693  (5 mm shears, 23/36/45 cm shafts, vessels up to 7 mm)
//   https://image-ppubs.uspto.gov/dirsearch-public/print/downloadPdf/10238416  (mechanism, 55.5 kHz)
//   https://clinicaltrials.gov/study/NCT01009450  (ultrasonic division of cystic duct and artery)
//
// Original code, no third-party source adapted.
// Training only, not for clinical use.

using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Ultrasonic shears (proposed tool ID "ultrasonic_shears"). Single-action jaw: the clamp arm moves,
    /// the active blade is fixed. Press toggles the clamp; clamped on tissue, holding the action input for
    /// ActivateHoldS seals and divides, writing cut:&lt;id&gt; once per clamped structure per activation.
    /// critical_contact comes from InstrumentBase. Training only, not for clinical use.
    /// </summary>
    public class UltrasonicShears : TwoJawInstrument
    {
        /// <summary>Hold time, clamped on tissue, before the blade activates. Sim parameter, not a seal time.</summary>
        public const float ActivateHoldS = 1.0f;
        /// <summary>Visual fade of the "hot blade" cue after an activation ends. No event.</summary>
        public const float HotFadeS = 3.0f;

        // ---- dimensions, meters (hinge-local: hinge at z = 0, tip at z = JawLength) ----
        const float JawLen = 0.0146f;        // jaw and cut length
        const float ArmWidth = 0.00267f;     // jaw width
        const float ArmThick = 0.0009f;
        const float PadWidth = 0.0018f;
        const float PadThick = 0.00045f;
        const float PadShort = 0.0005f;      // pad ends short of the tip
        const float PadEmbed = 0.00005f;     // pad sits slightly into the arm (no z-fight)
        const float ClosedGap = 0.0001f;     // pad bottom above blade top when closed (no z-fight)
        const float BladeBaseDia = 0.0016f;  // active blade tapers toward the tip
        const float BladeTipDia = 0.0011f;
        const float BladeStepZ = 0.009f;     // where the blade steps down
        const float BladeAxisY = -BladeBaseDia * 0.5f; // blade top at y = 0

        // ---- bite capsule, tool-local ----
        const float BiteRadius = 0.0015f;
        const float BiteAxisY = -0.0004f;
        const float BiteInset = 0.001f;

        const float ArmingBlend = 0.35f;     // max blade warm-up shown while arming
        const float HotBlend = 0.5f;         // blade warmth right after an activation

        static readonly Color Silver = new Color(0.82f, 0.83f, 0.85f);
        static readonly Color Energised = new Color(1f, 0.55f, 0.1f); // same as Hook
        static readonly Color PadWhite = new Color(0.93f, 0.93f, 0.90f);

        /// <summary>Layers the bite capsule tests. Exclude a clip layer here if clips get MeshColliders.</summary>
        public LayerMask BiteMask = ~0;
        /// <summary>
        /// Bite counts only MeshColliders (CaseLoader gives each structure mesh one), so a clip with a
        /// primitive collider parented under a tube is not mistaken for the tube. Set false if structures
        /// ever get non-mesh colliders, or cuts stop.
        /// </summary>
        public bool BiteMeshCollidersOnly = true;

        public override string ToolId { get { return LibraryIds.UltrasonicShears; } }
        public override string DisplayName { get { return "ultrasonic shears"; } }
        public override string ActionHelp { get { return "LMB or Space: clamp/open. Clamp on tissue and keep holding 1 s: seal + divide"; } }

        protected override float JawLength { get { return JawLen; } }
        protected override float JawOpenAngle { get { return 45f; } }
        protected override bool BothJawsMove { get { return false; } }
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.006f); } }
        protected override float ProbeRadius { get { return 0.003f; } }

        /// <summary>Blade energised: clamped on tissue and held for ActivateHoldS, until release or open.</summary>
        public bool Active { get; private set; }
        /// <summary>0..1 progress of the activation hold on a non-empty clamp (for a HUD).</summary>
        public float ArmingProgress { get { return _clamped.Count > 0 ? Mathf.Clamp01(_hold / ActivateHoldS) : 0f; } }
        /// <summary>Visual-only residual heat after an activation.</summary>
        public bool BladeHot { get { return Active || _hot > 0f; } }

        float _hold;
        float _hot;                          // seconds of the hot-blade fade left
        bool _warnedUnapproved;
        bool _bladeColourSet;
        Color _bladeShown;
        readonly List<AnatomyStructure> _clamped = new List<AnatomyStructure>();
        readonly HashSet<AnatomyStructure> _cutThisActivation = new HashSet<AnatomyStructure>();
        readonly Collider[] _biteHits = new Collider[16];
        readonly List<AnatomyStructure> _bite = new List<AnatomyStructure>();
        readonly List<Renderer> _blade = new List<Renderer>();

        // ---------------------------------------------------------------- build

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            if (upper)
            {
                // Clamp arm: the only moving jaw. Tinted by the base (yellow / red on contact).
                float padBottom = ClosedGap;
                float padTop = padBottom + PadThick;
                float armBottom = padTop - PadEmbed;
                GameObject arm = MakeTipPart(PrimitiveType.Cube, "ClampArm", hinge, color);
                arm.transform.localScale = new Vector3(ArmWidth, ArmThick, JawLen);
                arm.transform.localPosition = new Vector3(0f, armBottom + ArmThick * 0.5f, JawLen * 0.5f);

                float padLen = JawLen - PadShort;
                GameObject pad = MakePart(PrimitiveType.Cube, "TissuePad", hinge, PadWhite);
                pad.transform.localScale = new Vector3(PadWidth, PadThick, padLen);
                pad.transform.localPosition = new Vector3(0f, padBottom + PadThick * 0.5f, padLen * 0.5f);
                return;
            }

            // Active blade: fixed, built straight so the tip stays on the shaft axis. MakePart, not
            // MakeTipPart: the blade colour is driven here and must not be overwritten by the base tint.
            _blade.Clear();
            float tipR = BladeTipDia * 0.5f;
            float distalLen = JawLen - tipR - BladeStepZ;

            AddBladePart(PrimitiveType.Cylinder, "BladeProximal", hinge,
                new Vector3(BladeBaseDia, BladeStepZ * 0.5f, BladeBaseDia),
                new Vector3(0f, BladeAxisY, BladeStepZ * 0.5f), true);
            AddBladePart(PrimitiveType.Cylinder, "BladeDistal", hinge,
                new Vector3(BladeTipDia, distalLen * 0.5f, BladeTipDia),
                new Vector3(0f, BladeAxisY, BladeStepZ + distalLen * 0.5f), true);
            AddBladePart(PrimitiveType.Sphere, "BladeCap", hinge,
                new Vector3(BladeTipDia, BladeTipDia, BladeTipDia),
                new Vector3(0f, BladeAxisY, JawLen - tipR), false);

            _bladeColourSet = false;
            SetBladeColour(Silver);
        }

        void AddBladePart(PrimitiveType type, string partName, Transform hinge, Vector3 scale, Vector3 pos, bool alongZ)
        {
            GameObject go = MakePart(type, partName, hinge, Silver);
            if (alongZ) go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // cylinder Y axis -> Z
            go.transform.localScale = scale;
            go.transform.localPosition = pos;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) _blade.Add(r);
        }

        // ---------------------------------------------------------------- clamp

        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            // Pose is fresh: SetClosed has just called RefreshNow. Copy, never keep the base's list.
            _clamped.Clear();
            _hold = 0f;
            StopActivation();
            if (between == null || between.Count == 0) return;

            QueryBite();
            for (int i = 0; i < between.Count; i++)
            {
                AnatomyStructure s = between[i];
                if (s != null && _bite.Contains(s) && !_clamped.Contains(s)) _clamped.Add(s);
            }
        }

        protected override void OnOpened()
        {
            _clamped.Clear();
            _hold = 0f;
            StopActivation();
        }

        // ---------------------------------------------------------------- per frame

        protected override void TickVariant()
        {
            float dt = Time.unscaledDeltaTime; // same clock as TelemetryHub t and the base jaw
            if (!Active && _hot > 0f) _hot = Mathf.Max(0f, _hot - dt);

            if (!Closed || !ActionHeld)
            {
                _hold = 0f;
                StopActivation();
                UpdateBladeColour();
                return;
            }

            _hold = Mathf.Min(_hold + dt, ActivateHoldS); // bounded; activation needs exactly ActivateHoldS
            // Energy only on tissue and with the jaws fully closed (Jaw reaches exactly 0 well within 1 s).
            if (!Active && _hold >= ActivateHoldS && _clamped.Count > 0 && Jaw <= 0f)
            {
                Active = true;
                _cutThisActivation.Clear();
            }
            if (Active) SealAndDivide();
            UpdateBladeColour();
        }

        void SealAndDivide()
        {
            if (_cutThisActivation.Count >= _clamped.Count) return; // everything clamped is already divided
            QueryBite();
            for (int i = 0; i < _clamped.Count; i++)
            {
                AnatomyStructure s = _clamped[i];
                if (s == null || _cutThisActivation.Contains(s) || !_bite.Contains(s)) continue;
                // Marked only when the line was written, like Hook: an activation that began before
                // task_start still reports its cut once the task runs.
                if (TryLogCut(s)) _cutThisActivation.Add(s);
            }
        }

        bool TryLogCut(AnatomyStructure s)
        {
            if (!Ids.IsValidTool(ToolId))
            {
                // Unapproved ID: the hub would write the cut with the tool stripped (unattributed evidence).
                TelemetryHub hub = TelemetryHub.Instance;
                if (!_warnedUnapproved && hub != null && hub.TaskRunning)
                {
                    _warnedUnapproved = true;
                    Debug.LogWarning("[" + ToolId + "] tool ID is proposed, not on the AGENTS.md 2.3 list: cut lines are not written until the owner approves it.");
                }
                return false;
            }
            return LogCut(s);
        }

        /// <summary>Structures crossing the closed jaw stack right now, into _bite (each once).</summary>
        void QueryBite()
        {
            _bite.Clear();
            Vector3 a = transform.TransformPoint(new Vector3(0f, BiteAxisY, -JawLen + BiteInset));
            Vector3 b = transform.TransformPoint(new Vector3(0f, BiteAxisY, -BiteInset));
            int n = Physics.OverlapCapsuleNonAlloc(a, b, BiteRadius, _biteHits, BiteMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider col = _biteHits[i];
                _biteHits[i] = null;
                if (col == null) continue;
                if (BiteMeshCollidersOnly && !(col is MeshCollider)) continue; // anatomy only, never a clip primitive
                AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
                if (s == null || string.IsNullOrEmpty(s.Id) || _bite.Contains(s)) continue;
                _bite.Add(s);
            }
        }

        void StopActivation()
        {
            if (Active) _hot = HotFadeS;
            Active = false;
        }

        void UpdateBladeColour()
        {
            float w = 1f;
            if (!Active)
            {
                w = 0f;
                if (Closed && ActionHeld && _clamped.Count > 0) w = ArmingBlend * Mathf.Clamp01(_hold / ActivateHoldS);
                if (_hot > 0f) w = Mathf.Max(w, HotBlend * (_hot / HotFadeS));
            }
            SetBladeColour(Color.Lerp(Silver, Energised, w));
        }

        void SetBladeColour(Color c)
        {
            if (_bladeColourSet && c == _bladeShown) return;
            for (int i = 0; i < _blade.Count; i++)
            {
                Renderer r = _blade[i];
                if (r != null) r.material.color = c; // material already instanced by MakePart: no allocation
            }
            _bladeShown = c;
            _bladeColourSet = true;
        }

        protected override void ResetVariant()
        {
            _clamped.Clear();
            _cutThisActivation.Clear();
            _bite.Clear();
            _hold = 0f;
            _hot = 0f;
            Active = false;
            _bladeColourSet = false;
            SetBladeColour(Silver);
        }

        void OnDisable()
        {
            // Hidden tool: drop the clamp set and any activation so nothing fires from a stale clamp when it
            // is shown again (the jaw may still be closed; open and re-clamp to fire). Renderers are not
            // touched here (teardown safe); the next TickVariant repaints the blade silver.
            // InstrumentBase defines no OnEnable/OnDisable, so this hides nothing.
            _clamped.Clear();
            _cutThisActivation.Clear();
            _hold = 0f;
            _hot = 0f;
            Active = false;
        }
    }
}
