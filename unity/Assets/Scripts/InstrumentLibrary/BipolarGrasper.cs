// BipolarGrasper: library instrument, owner B.
//
// Emulates: a 5 mm laparoscopic bipolar grasping forceps (about 310 mm working length, 14 mm
// double-action atraumatic jaws, handle without ratchet). Each jaw is one electrode, insulated from
// the other, so current flows only through tissue clamped between the jaws, not through the patient.
// The effect is desiccation and sealing (coaptation). Bipolar coagulation does NOT divide tissue:
// scissors must follow.
//
// Tasks and steps: chole_cvs only, optional and unscored (hemostasis practice, cystic artery
// coagulation close to the gallbladder). It never completes clip_artery, clip_duct, divide_artery
// or divide_duct. Not used in fls_peg_transfer or fls_pattern_cut.
//
// Tool ID: LibraryIds.BipolarGrasper ("bipolar_grasper"), PROPOSED, needs owner approval
// (contract change to AGENTS.md 2.3, the validator and C's scorer). Until then
// TelemetryHub.RegisterTool refuses it, so no pose lines are written for this tool. Keep it out of
// assessed runs until the ID is approved.
//
// Action input (LMB or Space on desktop, VR trigger through the same Press / ActionHeld):
//   press while open   -> jaws close and the structures in the bite are snapshotted. Keep holding:
//                         0.4 s after that press, with the jaw fully closed and tissue still in the
//                         bite, energy turns on (Coagulating) until the input is released.
//   release early      -> plain grasp, no energy. Releasing while energised stops the energy; the
//                         jaws stay closed and keep grasping.
//   press while closed -> jaws open, energy off, bite emptied. Coagulating again needs a fresh grasp.
// The 0.4 s delay is a UI debounce, not a clinical value. In the OR bipolar energy is usually a
// separate foot pedal; this single-input mapping stands in for grasp, check, pedal.
//
// Events: this class writes NONE. critical_contact:<structure_id> is written only by InstrumentBase,
// once per contact entry with a critical structure while a task runs (with the proposed ID
// unregistered the hub writes it without a tool field and logs an error). No cut:<id> (coagulation
// does not divide), no clip_placed:<id> (a sealed artery is not a clip). Coagulation is not on the
// closed event list, so it stays a local raw metric (CoagulatedSeconds) with no sourced target: show
// no pass line and keep it out of any score (AGENTS.md 2.6).
//
// Unconfirmed values: the 25 deg jaw opening and the 2.8 x 1.1 mm jaw section are engineering
// estimates; the 14 mm jaw length comes from one manufacturer page (other models differ).
//
// Sources:
//   https://www.ogmagazine.org.au/17/4-17/laparoscopic-energy-sources/
//   https://www.journals.vu.lt/lietuvos-chirurgija/en/article/view/30720/30725
//
// Training only, not for clinical use.

using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Bipolar energy grasper (proposed tool ID "bipolar_grasper"). Holds tissue like an atraumatic
    /// grasper and coagulates what was in the bite when it closed, while the action input stays held
    /// past 0.4 s and the jaws are fully closed. Accrues coagulated seconds per structure (scaled time,
    /// so an overlay pause adds none). Never cuts; writes no events of its own.
    /// Pose rule from InstrumentBase: origin = tip, local +Z from the port pivot to the tip, meters.
    /// </summary>
    public class BipolarGrasper : TwoJawInstrument
    {
        // Jaw section (estimates limited by the 5 mm port) and rounded cap length, meters.
        // The shaft (0.30 m, 4 mm) is built by InstrumentBase.
        const float JawWidth = 0.0028f;
        const float JawThick = 0.0011f;
        const float JawCapLen = 0.001f;

        // Behaviour.
        const float EnergiseDelay = 0.4f;       // s from the closing press, UI debounce
        const float ClosedJawThreshold = 0.05f; // energy only once the jaw is visibly shut
        const float CriticalBlinkHz = 4f;

        static readonly Color EnergyBlue = new Color(0.25f, 0.55f, 1.0f);
        static readonly Color WarnRed = new Color(1f, 0f, 0f);
        static readonly Color InsulatorColor = new Color(0.12f, 0.12f, 0.14f);
        static readonly Color BandColor = new Color(0.2f, 0.45f, 0.95f);
        static readonly Color PinColor = new Color(0.7f, 0.7f, 0.72f);

        public override string ToolId { get { return LibraryIds.BipolarGrasper; } }
        public override string DisplayName { get { return "bipolar grasper"; } }
        public override string ActionHelp
        {
            get { return "LMB or Space: close/open jaws; keep holding 0.4 s after closing on tissue: coagulate"; }
        }

        protected override float JawLength { get { return 0.014f; } }
        protected override float JawOpenAngle { get { return 25f; } }
        protected override float JawSpeed { get { return 8f; } }                  // 0.125 s travel, shorter than the 0.4 s delay
        protected override JawInput InputMode { get { return JawInput.Toggle; } } // arming relies on toggle-on-press
        protected override bool BothJawsMove { get { return true; } }             // double-action jaws

        /// <summary>True while energy is on: closed on tissue from the bite, input held past 0.4 s.</summary>
        public bool Coagulating { get; private set; }

        /// <summary>
        /// Scaled seconds of energy per structure Id since the last tool reset (task reset). Raw local
        /// metric: not in telemetry, no sourced target, never scored. Accrues before task_start too.
        /// </summary>
        public IReadOnlyDictionary<string, float> CoagulatedSeconds { get { return _coagSeconds; } }

        /// <summary>Scaled seconds of the current activation; 0 while not coagulating.</summary>
        public float CurrentActivationSeconds { get; private set; }

        /// <summary>Coagulated seconds for one structure Id, 0 if none.</summary>
        public float CoagulatedSecondsFor(string id)
        {
            float v;
            if (string.IsNullOrEmpty(id) || !_coagSeconds.TryGetValue(id, out v)) return 0f;
            return v;
        }

        // Allocated once, only cleared.
        readonly List<AnatomyStructure> _bite = new List<AnatomyStructure>(8);
        readonly Dictionary<string, float> _coagSeconds = new Dictionary<string, float>(8);

        bool _armed;           // a closing press whose hold has not been released yet
        float _pressTime;      // unscaled time of that press
        int _pressFrame = -1;  // frame of that press (covers a driver that sets ActionHeld a frame late)
        bool _biteHasCritical;

        // ---- input ----

        public override void Press()
        {
            bool wasClosed = Closed;
            base.Press(); // toggles; closing runs RefreshNow and OnClosedOn synchronously
            if (!wasClosed && Closed)
            {
                _armed = true;
                _pressTime = Time.unscaledTime;
                _pressFrame = Time.frameCount;
            }
        }

        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            // Copy: the base reuses its list.
            ClearBite();
            if (between == null) return;
            for (int i = 0; i < between.Count; i++)
            {
                AnatomyStructure s = between[i];
                if (s == null) continue;
                _bite.Add(s);
                if (s.Critical) _biteHasCritical = true;
            }
        }

        protected override void OnOpened()
        {
            StopEnergy();
            ClearBite();
        }

        // ---- per frame ----

        protected override void TickVariant()
        {
            // (1) Tissue that slipped out of the closed jaws, or was destroyed, leaves the bite for good.
            //     Nothing new is ever added, so sweeping closed jaws across tissue coagulates nothing.
            if (Closed && _bite.Count > 0) PruneBite();

            // (2) Energy needs the input held continuously since the closing press.
            bool held = ActionHeld || Time.frameCount == _pressFrame;
            if (!held || !Closed)
            {
                StopEnergy();
                return;
            }

            // (3) Gate: armed, tissue in the bite, delay passed, jaw shut. Current flows only through
            //     tissue clamped between fully closed jaws.
            Coagulating = _armed
                && _bite.Count > 0
                && Time.unscaledTime - _pressTime >= EnergiseDelay
                && Jaw <= ClosedJawThreshold;

            if (!Coagulating)
            {
                CurrentActivationSeconds = 0f;
                return;
            }

            // (4) Every structure in the bite accrues time (e.g. cystic_artery with the gallbladder wall).
            //     Scaled time: an overlay with "pause":true (timeScale 0) adds nothing.
            float dt = Time.deltaTime;
            CurrentActivationSeconds += dt;
            for (int i = 0; i < _bite.Count; i++)
            {
                string id = _bite[i].Id;
                if (string.IsNullOrEmpty(id)) continue;
                float v;
                _coagSeconds.TryGetValue(id, out v);
                _coagSeconds[id] = v + dt;
            }
        }

        void PruneBite()
        {
            // Touching is a dictionary key collection: Contains is a hash lookup and boxes no enumerator.
            ICollection<AnatomyStructure> touching = Touching as ICollection<AnatomyStructure>;
            bool critical = false;
            for (int i = _bite.Count - 1; i >= 0; i--)
            {
                AnatomyStructure s = _bite[i];
                if (s == null || !IsTouching(touching, s)) { _bite.RemoveAt(i); continue; }
                if (s.Critical) critical = true;
            }
            _biteHasCritical = critical;
        }

        bool IsTouching(ICollection<AnatomyStructure> touching, AnatomyStructure s)
        {
            if (touching != null) return touching.Contains(s);
            foreach (AnatomyStructure t in Touching) if (t == s) return true; // fallback, not the normal path
            return false;
        }

        protected override void ResetVariant()
        {
            StopEnergy();
            ClearBite();
            _pressFrame = -1;
            _coagSeconds.Clear(); // per attempt: ResetTool runs on a task reset
        }

        // SetVisible(false) deactivates the GameObject, so LateUpdate and Tick stop; clear energy here
        // or Coagulating would stay true while hidden.
        void OnDisable()
        {
            StopEnergy();
            ClearBite();
        }

        void StopEnergy()
        {
            Coagulating = false;
            CurrentActivationSeconds = 0f;
            _armed = false;
        }

        void ClearBite()
        {
            _bite.Clear();
            _biteHasCritical = false;
        }

        // ---- visuals (primitives; owner A's model replaces them via SetVisual) ----

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            // Hinge at z = -JawLength; the jaw runs toward +Z and its rounded cap ends exactly at the
            // tool origin (hinge z = JawLength). Closed jaws meet at y = 0: stack 2.8 x 2.2 mm, fits a
            // 5 mm port.
            float y = upper ? JawThick * 0.5f : -JawThick * 0.5f;
            float bodyLen = JawLength - JawCapLen * 0.5f; // 0.0135

            GameObject body = MakeTipPart(PrimitiveType.Cube, upper ? "JawUpper" : "JawLower", hinge, color);
            body.transform.localScale = new Vector3(JawWidth, JawThick, bodyLen);
            body.transform.localPosition = new Vector3(0f, y, bodyLen * 0.5f);

            // Sphere is 1 unit across: z extent = JawCapLen, centred at the body end so it ends at
            // hinge z = JawLength.
            GameObject tip = MakeTipPart(PrimitiveType.Sphere, "JawTip", hinge, color);
            tip.transform.localScale = new Vector3(JawWidth, JawThick, JawCapLen);
            tip.transform.localPosition = new Vector3(0f, y, bodyLen);
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // Cylinders are 2 units tall and 1 across: scale.y is half the length.
            // Black insulator collar, r 2.5 mm over the base shaft's r 2.0 mm, z -0.017 to -0.014.
            GameObject ins = MakePart(PrimitiveType.Cylinder, "Insulator", parent, InsulatorColor);
            ins.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ins.transform.localScale = new Vector3(0.0050f, 0.0015f, 0.0050f);
            ins.transform.localPosition = new Vector3(0f, 0f, -0.0155f);

            // Blue bipolar band, r 2.6 mm, 1.2 mm long, centred at z = -0.018 (clear of the collar).
            GameObject band = MakePart(PrimitiveType.Cylinder, "BipolarBand", parent, BandColor);
            band.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            band.transform.localScale = new Vector3(0.0052f, 0.0006f, 0.0052f);
            band.transform.localPosition = new Vector3(0f, 0f, -0.018f);

            // Clevis pin across X at the hinge, 1 mm diameter, 3.2 mm long.
            GameObject pin = MakePart(PrimitiveType.Cylinder, "Pin", parent, PinColor);
            pin.transform.localRotation = Quaternion.Euler(0f, 0f, 90f); // cylinder Y axis to X
            pin.transform.localScale = new Vector3(0.0010f, 0.0016f, 0.0010f);
            pin.transform.localPosition = new Vector3(0f, 0f, -JawLength);
        }

        protected override Color Tint(Color normal)
        {
            if (!Coagulating) return normal; // base grey / yellow / red contact colours stay
            if (!_biteHasCritical) return EnergyBlue;
            // Energy on a critical structure: alternate blue and red so the warning is not hidden.
            return Mathf.Repeat(Time.unscaledTime * CriticalBlinkHz, 1f) < 0.5f ? EnergyBlue : WarnRed;
        }
    }
}
