// BipolarGrasper: 5 mm laparoscopic bipolar grasping forceps (double-action atraumatic jaws, no
// ratchet). Each jaw is one electrode, insulated from the other; current flows only through tissue
// clamped between the jaws. The effect is desiccation and sealing (coaptation). It never divides
// tissue: scissors must follow.
//
// Tasks: chole_cvs only, optional and unscored (hemostasis practice, cystic artery coagulation close
// to the gallbladder). It does NOT complete clip_artery, clip_duct, divide_artery or divide_duct.
// Not used in fls_peg_transfer or fls_pattern_cut.
//
// Tool ID: "bipolar_grasper" (LibraryIds.BipolarGrasper). PROPOSED, needs owner approval (contract
// change to AGENTS.md 2.3). TelemetryHub.RegisterTool refuses it until then, so no pose lines are
// written for this tool. Keep it out of assessed runs until the ID is approved.
//
// Action input (LMB or Space, or the VR trigger through Press/ActionHeld):
//   - press while open: jaws close and the bite (structures in the probe at that moment) is taken.
//     Keep holding: after 0.4 s from that press, with the jaws fully closed and tissue still in the
//     bite, the jaws are energised (Coagulating) for as long as the input stays held. Releasing stops
//     the energy; the jaws stay closed and keep grasping. Releasing before 0.4 s is a plain grasp.
//   - press while closed: jaws open, energy stops, the bite is emptied.
//   - to coagulate again: tap to open, then press and hold to re-grasp (a fresh bite).
//   The 0.4 s delay is a UI debounce from the brief, not a clinical value. In the OR bipolar energy is
//   usually a separate foot pedal; this single-input mapping stands in for grasp, check, pedal.
//
// Events written by this class: none. critical_contact:<structure_id> comes from InstrumentBase once
// per contact entry with a critical structure while a task runs (with the proposed ID unregistered
// the hub writes it without a tool field and logs an error). Coagulation writes NO cut: (bipolar
// seals, it does not divide) and NO clip_placed: (a sealed artery is not a clip). There is no
// coagulation event on the closed list; CoagulatedSeconds is a local raw metric only, has no sourced
// target (AGENTS.md 2.6) and must not be scored or given a pass line.
//
// Unconfirmed values: 25 deg jaw opening and 2.8 x 1.1 mm jaw section are engineering estimates;
// 14 mm jaw length is from one manufacturer page (other models differ).
//
// Sources:
//   https://www.ogmagazine.org.au/17/4-17/laparoscopic-energy-sources/
//   https://www.journals.vu.lt/lietuvos-chirurgija/en/article/view/30720/30725
//   https://sages.org/wiki/principles-laparoscopic-hemostasis
//
// Training only, not for clinical use.

using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Bipolar energy grasper (proposed tool ID "bipolar_grasper"). Grasps like an atraumatic grasper;
    /// energises only while closed on tissue that was in the bite at the closing press, the input has
    /// been held 0.4 s from that press, and the jaws are fully closed. Accrues coagulated seconds per
    /// structure (scaled time, so an overlay pause adds none). Writes no events of its own.
    /// Pose rule from InstrumentBase: origin = tip, local +Z from the port pivot toward the tip, meters.
    /// </summary>
    public class BipolarGrasper : TwoJawInstrument
    {
        /// <summary>Hold time from the closing press before energy starts (UI debounce, not clinical).</summary>
        const float EnergiseDelay = 0.4f;
        /// <summary>Jaw value at or below which the jaws count as fully closed on the tissue.</summary>
        const float ClosedJawGate = 0.05f;

        // Jaw cross-section (estimates limited by the 5 mm port) and the rounded cap length.
        const float JawWidth = 0.0028f;
        const float JawThickness = 0.0011f;
        const float CapLength = 0.001f;

        static readonly Color EnergyBlue = new Color(0.25f, 0.55f, 1.0f);
        static readonly Color WarningRed = Color.red;
        static readonly Color InsulatorColor = new Color(0.12f, 0.12f, 0.14f);
        static readonly Color BandColor = new Color(0.2f, 0.45f, 0.95f);
        static readonly Color PinColor = new Color(0.7f, 0.7f, 0.72f);

        public override string ToolId { get { return LibraryIds.BipolarGrasper; } }
        public override string DisplayName { get { return "bipolar grasper"; } }
        public override string ActionHelp { get { return "LMB or Space: close/open jaws; keep holding 0.4 s after closing on tissue: coagulate"; } }

        protected override float JawLength { get { return 0.014f; } }
        protected override float JawOpenAngle { get { return 25f; } }
        protected override JawInput InputMode { get { return JawInput.Toggle; } } // arming relies on toggle-on-press
        protected override bool BothJawsMove { get { return true; } }             // double-action jaws
        protected override float JawSpeed { get { return 8f; } }                  // 0.125 s travel, shorter than the 0.4 s delay

        /// <summary>True while energy is applied to the bite this frame.</summary>
        public bool Coagulating { get; private set; }

        /// <summary>
        /// Scaled seconds of energy per structure ID since the last tool reset (task reset). Raw local
        /// metric: not in telemetry, no sourced target, never scored. Accrues before task_start too.
        /// </summary>
        public IReadOnlyDictionary<string, float> CoagulatedSeconds { get { return _coagSeconds; } }

        /// <summary>Scaled seconds the energy has been on in the current activation (since the closing press).</summary>
        public float CurrentActivationSeconds { get { return _activationSeconds; } }

        bool _armed;            // a closing press whose hold has not been released yet
        float _pressTime;       // unscaled time of that press
        int _pressFrame = -1;   // frame of that press (covers a driver that sets ActionHeld a frame late)
        bool _biteHasCritical;
        float _activationSeconds;

        // Allocated once, only cleared.
        readonly List<AnatomyStructure> _bite = new List<AnatomyStructure>(8);
        readonly Dictionary<string, float> _coagSeconds = new Dictionary<string, float>(8);

        /// <summary>Scaled seconds coagulated on the structure with this ID, 0 if none.</summary>
        public float CoagulatedSecondsFor(string id)
        {
            if (string.IsNullOrEmpty(id)) return 0f;
            float v;
            return _coagSeconds.TryGetValue(id, out v) ? v : 0f;
        }

        // ---- input ----

        public override void Press()
        {
            bool wasClosed = Closed;
            base.Press(); // toggles; on closing it calls OnClosedOn synchronously with the bite
            if (!wasClosed && Closed)
            {
                _armed = true;
                _pressTime = Time.unscaledTime;
                _pressFrame = Time.frameCount;
                _activationSeconds = 0f;
            }
        }

        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            // Copy: the base reuses the list it passes in.
            _bite.Clear();
            if (between != null)
            {
                for (int i = 0; i < between.Count; i++)
                {
                    AnatomyStructure s = between[i];
                    if (s == null || string.IsNullOrEmpty(s.Id) || _bite.Contains(s)) continue;
                    _bite.Add(s);
                }
            }
            RecomputeCritical();
        }

        protected override void OnOpened()
        {
            Coagulating = false;
            _armed = false;
            _activationSeconds = 0f;
            ClearBite();
        }

        // ---- per frame ----

        protected override void TickVariant()
        {
            // (1) Tissue that slipped out of the bite (or was destroyed) leaves it for good. Nothing is
            // ever added after closing, so sweeping closed jaws across tissue coagulates nothing new.
            if (Closed && _bite.Count > 0) PruneBite();

            // (2) Energy only while the closing press is still held and the jaws are closed.
            bool held = ActionHeld || Time.frameCount == _pressFrame;
            if (!held || !Closed)
            {
                _armed = false;
                Coagulating = false;
                return;
            }

            // (3) Current flows only through tissue clamped between fully closed jaws.
            Coagulating = _armed
                       && _bite.Count > 0
                       && Time.unscaledTime - _pressTime >= EnergiseDelay
                       && Jaw <= ClosedJawGate;
            if (!Coagulating) return;

            // (4) Every structure in the bite accrues time (e.g. cystic_artery with the gallbladder wall).
            // Scaled time: an overlay with "pause":true (timeScale 0) adds nothing.
            float dt = Time.deltaTime;
            _activationSeconds += dt;
            for (int i = 0; i < _bite.Count; i++)
            {
                string id = _bite[i].Id;
                float v;
                _coagSeconds.TryGetValue(id, out v);
                _coagSeconds[id] = v + dt;
            }
        }

        void PruneBite()
        {
            // KeyCollection implements ICollection: Contains is a hash lookup and boxes no enumerator.
            ICollection<AnatomyStructure> touching = Touching as ICollection<AnatomyStructure>;
            for (int i = _bite.Count - 1; i >= 0; i--)
            {
                AnatomyStructure s = _bite[i];
                if (s == null || !IsTouching(touching, s)) _bite.RemoveAt(i);
            }
            RecomputeCritical();
        }

        bool IsTouching(ICollection<AnatomyStructure> touching, AnatomyStructure s)
        {
            if (touching != null) return touching.Contains(s);
            foreach (AnatomyStructure t in Touching) if (t == s) return true; // fallback, not the normal path
            return false;
        }

        void RecomputeCritical()
        {
            _biteHasCritical = false;
            for (int i = 0; i < _bite.Count; i++)
            {
                if (_bite[i] != null && _bite[i].Critical) { _biteHasCritical = true; return; }
            }
        }

        void ClearBite()
        {
            _bite.Clear();
            _biteHasCritical = false;
        }

        protected override void ResetVariant()
        {
            Coagulating = false;
            _armed = false;
            _pressFrame = -1;
            _activationSeconds = 0f;
            ClearBite();
            _coagSeconds.Clear(); // per attempt: ResetTool runs on a task reset
        }

        // SetVisible(false) deactivates the GameObject, so LateUpdate and Tick stop; clear the energy
        // here or Coagulating would stay true while hidden.
        void OnDisable()
        {
            Coagulating = false;
            _armed = false;
            ClearBite();
        }

        // ---- visuals (primitives; owner A supplies a real model later via SetVisual) ----

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            // Hinge at z = -JawLength; the jaw runs toward +Z and its rounded cap ends exactly at the
            // tool origin (z = 0). Closed jaws meet at y = 0: stack 2.8 x 2.2 mm, fits a 5 mm port.
            float y = upper ? JawThickness * 0.5f : -JawThickness * 0.5f;
            float bodyLength = JawLength - CapLength * 0.5f;

            GameObject body = MakeTipPart(PrimitiveType.Cube, upper ? "JawUpper" : "JawLower", hinge, color);
            body.transform.localScale = new Vector3(JawWidth, JawThickness, bodyLength);
            body.transform.localPosition = new Vector3(0f, y, bodyLength * 0.5f);

            // Sphere is 1 unit across: z extent = CapLength, centred so it ends at hinge z = JawLength.
            GameObject cap = MakeTipPart(PrimitiveType.Sphere, "JawTip", hinge, color);
            cap.transform.localScale = new Vector3(JawWidth, JawThickness, CapLength);
            cap.transform.localPosition = new Vector3(0f, y, JawLength - CapLength * 0.5f);
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // Cylinders are 2 units tall and 1 across: scale.y is half the length.
            // Black insulator collar, r 2.5 mm over the base shaft's r 2.0 mm, z -0.017 to -0.014.
            GameObject insulator = MakePart(PrimitiveType.Cylinder, "Insulator", parent, InsulatorColor);
            insulator.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            insulator.transform.localScale = new Vector3(0.0050f, 0.0015f, 0.0050f);
            insulator.transform.localPosition = new Vector3(0f, 0f, -0.0155f);

            // Blue bipolar band, r 2.6 mm, 1.2 mm long, centred at z = -0.018 (clear of the collar).
            GameObject band = MakePart(PrimitiveType.Cylinder, "BipolarBand", parent, BandColor);
            band.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            band.transform.localScale = new Vector3(0.0052f, 0.0006f, 0.0052f);
            band.transform.localPosition = new Vector3(0f, 0f, -0.018f);

            // Clevis pin across X at the hinge, 1.0 mm diameter, 3.2 mm long.
            GameObject pin = MakePart(PrimitiveType.Cylinder, "Pin", parent, PinColor);
            pin.transform.localRotation = Quaternion.Euler(0f, 0f, 90f); // cylinder Y axis to X
            pin.transform.localScale = new Vector3(0.0010f, 0.0016f, 0.0010f);
            pin.transform.localPosition = new Vector3(0f, 0f, -JawLength);
        }

        protected override Color Tint(Color normal)
        {
            if (!Coagulating) return normal; // base grey / yellow / red contact colours stay
            if (!_biteHasCritical) return EnergyBlue;
            // Energy on a critical structure: alternate blue and red at 4 Hz so the warning stays visible.
            return Mathf.Repeat(Time.unscaledTime * 4f, 1f) < 0.5f ? EnergyBlue : WarningRed;
        }
    }
}
