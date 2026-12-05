using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Laparoscopic needle driver (needle holder): a reusable 5 mm instrument, about 0.30-0.33 m working
    /// length, with short, stiff, blunt jaws carrying a serrated carbide insert and a handle ratchet that
    /// keeps the jaws clamped on a curved needle with no grip force. Single action: one jaw moves, the
    /// other stays on the shaft axis.
    ///
    /// Tasks: built for FLS Task 5, intracorporeal suturing (two drivers, 2-0 silk on a 26 mm half-circle
    /// taper needle). No current task uses it: fls_peg_transfer and fls_pattern_cut do not, and no chole_cvs
    /// step (retract_gallbladder ... divide_artery) involves suturing. A suturing task ID (C) and needle or
    /// knot events (B, contract change) do not exist yet.
    ///
    /// Tool ID: needle_driver_R by default (LibraryIds.NeedleDriverR); set HandToolId to needle_driver_L
    /// BEFORE Init for the left hand. Both IDs are PROPOSED and need the owner's approval (contract change
    /// to AGENTS.md 2.3, validator and scorer). Until then TelemetryHub.RegisterTool refuses them (no pose
    /// lines) and InstrumentRack cannot equip the tool.
    ///
    /// Action input (Toggle, the ratchet): press 1 closes the jaws and locks them (Locked = true); holding
    /// or letting go of the input changes nothing; press 2 releases the ratchet and the jaws open. Jaw on
    /// pose lines: 1 open, 0 closed and locked, in-between values while the jaw travels (about 0.1 s).
    /// VR input must call Press once per trigger rising edge only, never on release.
    ///
    /// Events: writes none itself (never LogCut or LogEvent). critical_contact:&lt;structure_id&gt; comes
    /// from InstrumentBase, once per contact entry with a critical structure while a task runs. Closing
    /// on tissue has no closed-list event, so nothing is written. No needle or suture simulation yet:
    /// HoldingNeedle is a placeholder that stays false.
    ///
    /// Limits: the jaws have no collider and never move anatomy. InstrumentBase gives the tool no roll
    /// around the shaft (LookRotation with world up), so the wrist pronation that drives a real needle
    /// cannot be done yet; the jaws always open in the vertical plane.
    ///
    /// Sources:
    ///   https://www.flsprogram.org/wp-content/uploads/2025/02/FLS-Remote-Testing-Materials-Supplies-2025.pdf
    ///   https://www.uhn.ca/Education/About-Us/Portfolios/Centres-of-Excellence/Temerty_Chang_Telesimulation_Centre/FLS/Pages/skills_modules_tasks.aspx
    ///   https://sites.uw.edu/uwgensurgtechskills/basic-laparoscopic-skills
    /// Jaw length, opening angle, jaw width and thickness are engineering estimates: no datasheet found
    /// gives them.
    ///
    /// Training only, not for clinical use.
    /// </summary>
    public class NeedleDriver : HandedTwoJawInstrument
    {
        // ---- geometry, meters (local to the tip, +Z toward the tip) ----
        const float JawLengthM = 0.010f;      // hinge to tip (estimate)
        const float OpenAngleDeg = 30f;       // moving jaw only; about 5 mm opening at the tip
        const float JawWidth = 0.0030f;       // X
        const float JawThickness = 0.0010f;   // Y; closed pair is 3.0 x 2.0 mm, fits a 5 mm clevis
        const float JawTail = 0.001f;         // jaw runs this far behind the hinge, inside the clevis

        const float InsertWidth = 0.0024f;
        const float InsertThickness = 0.0002f;
        const float InsertProud = 0.00015f;   // insert face past the jaw face: never coplanar
        const float InsertBackGap = 0.001f;   // insert starts this far ahead of the hinge
        const float InsertTipGap = 0.0005f;   // and stops this far short of the tip

        const float ClevisDiameter = 0.005f;  // the real 5 mm working end
        const float ClevisLength = 0.004f;
        const float ClevisLead = 0.0001f;     // front face 0.1 mm ahead of the shaft cap: no z-fighting

        const float BandDiameter = 0.0052f;   // proud of shaft and clevis: never coplanar
        const float BandLength = 0.002f;
        const float BandBehindHinge = 0.006f; // band centre, behind the hinge

        static readonly Color InsertColor = new Color(0.25f, 0.25f, 0.27f);
        static readonly Color SteelColor = new Color(0.62f, 0.63f, 0.66f);
        static readonly Color BandUnlocked = new Color(0.35f, 0.35f, 0.38f);
        static readonly Color BandLocked = new Color(0.2f, 0.7f, 1.0f); // cyan: not the yellow or red contact tints

        Renderer _band;
        bool _lastLocked;

        /// <summary>
        /// Acts as a field default: runs after the base initializer (grasper_L), before any serialized or
        /// inspector value, and before InstrumentRack compares ToolId right after AddComponent. No Unity API.
        /// </summary>
        public NeedleDriver() { HandToolId = LibraryIds.NeedleDriverR; }

        public override string DisplayName { get { return "needle driver"; } }
        public override string ActionHelp { get { return "LMB or Space: close and lock jaws / release"; } }

        protected override float JawLength { get { return JawLengthM; } }
        protected override float JawOpenAngle { get { return OpenAngleDeg; } }
        protected override float JawSpeed { get { return 10f; } }       // about 0.1 s per full travel
        protected override bool BothJawsMove { get { return false; } }  // single action: lower jaw fixed
        // Pinned to Toggle: Hold would release on letting go and defeat the ratchet.
        protected override JawInput InputMode { get { return JawInput.Toggle; } }

        /// <summary>Ratchet engaged. Exactly the commanded Closed state; flips at once while Jaw catches up.</summary>
        public bool Locked { get { return Closed; } }

        /// <summary>Placeholder for a future needle simulation. Nothing sets it true yet.</summary>
        public bool HoldingNeedle { get; private set; }

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            float side = upper ? 1f : -1f;

            // Jaw: tinted by the base (yellow on contact, red on critical contact). Tip at z = 0; the
            // extra JawTail sits behind the hinge, so no crack shows when the upper jaw opens.
            GameObject jaw = MakeTipPart(PrimitiveType.Cube, upper ? "jaw_upper" : "jaw_lower", hinge, color);
            jaw.transform.localScale = new Vector3(JawWidth, JawThickness, JawLengthM + JawTail);
            jaw.transform.localPosition = new Vector3(0f, side * JawThickness * 0.5f, (JawLengthM - JawTail) * 0.5f);

            // Carbide insert on the gripping face: not tinted, visible when open, hidden in the other jaw when closed.
            float insertLength = JawLengthM - InsertBackGap - InsertTipGap;
            GameObject insert = MakePart(PrimitiveType.Cube, upper ? "insert_upper" : "insert_lower", hinge, InsertColor);
            insert.transform.localScale = new Vector3(InsertWidth, InsertThickness, insertLength);
            insert.transform.localPosition = new Vector3(0f, side * (InsertThickness * 0.5f - InsertProud),
                                                         InsertBackGap + insertLength * 0.5f);
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // Clevis (jaw housing): z from -JawLength - ClevisLength to -JawLength, nudged forward by
            // ClevisLead so its front face is not coplanar with the 4 mm shaft cap.
            GameObject clevis = MakePart(PrimitiveType.Cylinder, "clevis", parent, SteelColor);
            clevis.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            clevis.transform.localScale = new Vector3(ClevisDiameter, ClevisLength * 0.5f, ClevisDiameter);
            clevis.transform.localPosition = new Vector3(0f, 0f, -JawLengthM - ClevisLength * 0.5f + ClevisLead);

            // Ratchet band: a visible stand-in for the handle ratchet, cyan while locked.
            GameObject band = MakePart(PrimitiveType.Cylinder, "ratchet_band", parent, BandUnlocked);
            band.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            band.transform.localScale = new Vector3(BandDiameter, BandLength * 0.5f, BandDiameter);
            band.transform.localPosition = new Vector3(0f, 0f, -JawLengthM - BandBehindHinge);
            _band = band.GetComponent<Renderer>();
            _lastLocked = false;
        }

        /// <summary>
        /// Closing on tissue has no closed-list event and there is no needle yet, so nothing happens here:
        /// no telemetry, no state, and HoldingNeedle stays false.
        /// </summary>
        protected override void OnClosedOn(List<AnatomyStructure> between) { }

        /// <summary>Releasing the ratchet opens the jaws, which lets go of anything held.</summary>
        protected override void OnOpened() { HoldingNeedle = false; }

        protected override void TickVariant()
        {
            bool locked = Locked;
            if (locked == _lastLocked) return; // write the material only on a state change
            _lastLocked = locked;
            PaintBand(locked);
        }

        protected override void ResetVariant()
        {
            HoldingNeedle = false;
            _lastLocked = false;
            PaintBand(false);
        }

        void PaintBand(bool locked)
        {
            // Null after SetVisual replaced the primitives (Unity null for a destroyed renderer).
            if (_band != null) _band.material.color = locked ? BandLocked : BandUnlocked;
        }
    }
}
