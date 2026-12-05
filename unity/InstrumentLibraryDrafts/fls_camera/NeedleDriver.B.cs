// NeedleDriver: laparoscopic needle driver (needle holder) for intracorporeal suturing.
//
// Real instrument: a reusable 5 mm laparoscopic needle holder, about 30-33 cm working length,
// with short, stiff, blunt jaws carrying a serrated tungsten-carbide insert, single-action
// (one fixed jaw), and a handle ratchet that keeps the jaws clamped on a curved needle with no
// grip force. Squeezing engages the ratchet; a second squeeze (or the release lever) frees it.
//
// Tasks and steps: intended for FLS Task 5, intracorporeal suturing (two needle drivers, 2-0 silk
// on a 26 mm half-circle taper needle). No current task uses it: fls_peg_transfer and
// fls_pattern_cut use graspers and scissors, and no chole_cvs step involves suturing, so in
// case_001 it can only produce critical_contact. A suturing task ID (C) and needle or knot events
// (B, contract change) do not exist yet.
//
// Tool ID: needle_driver_R by default (LibraryIds.NeedleDriverR); set HandToolId to
// needle_driver_L before Init for the left hand. Both IDs are PROPOSED, not on the AGENTS.md 2.3
// list: they need the owner's approval (contract change). Until then TelemetryHub.RegisterTool
// refuses them, so no pose lines are written for this tool.
//
// Action input (LMB or Space on desktop, one Press per trigger rising edge in VR): Toggle.
// Press 1 closes and locks the jaws (ratchet engaged, Locked = true, Jaw animates to 0).
// Press 2 releases them (Locked = false, Jaw animates to 1). Holding the input changes nothing,
// like a ratchet. A cyan band behind the jaws shows the lock state.
//
// Events: writes none itself (no LogCut, no LogEvent). critical_contact:<structure_id> is written
// only by InstrumentBase, once per contact entry with a critical structure while a task runs.
// Closing on tissue has no closed-list event, so nothing is written for it. HoldingNeedle is a
// placeholder that stays false until a needle simulation exists.
//
// Sources:
//   https://www.flsprogram.org/wp-content/uploads/2025/02/FLS-Remote-Testing-Materials-Supplies-2025.pdf
//   https://sites.uw.edu/uwgensurgtechskills/basic-laparoscopic-skills
//   https://www.uhn.ca/Education/About-Us/Portfolios/Centres-of-Excellence/Temerty_Chang_Telesimulation_Centre/FLS/Pages/skills_modules_tasks.aspx
// Jaw length (10 mm), opening angle (30 deg) and jaw cross-section (3.0 x 1.0 mm) are engineering
// estimates; no datasheet found gives them.
//
// Training only, not for clinical use.

using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Laparoscopic needle driver with a ratchet. Toggle input: a press closes and locks the jaws,
    /// the next press releases them. Single-action jaws: only the upper (+Y) jaw moves. No events
    /// of its own; critical_contact comes from InstrumentBase. No needle simulation yet.
    /// </summary>
    public class NeedleDriver : HandedTwoJawInstrument
    {
        // Jaw cross-section (each jaw), meters.
        const float JawWidth = 0.0030f;
        const float JawThickness = 0.0010f;
        // How far each jaw reaches back past the hinge into the clevis, so the hinge never shows a crack.
        const float JawTail = 0.001f;

        static readonly Color SteelColor = new Color(0.62f, 0.63f, 0.66f);
        static readonly Color InsertColor = new Color(0.25f, 0.25f, 0.27f);
        static readonly Color BandUnlocked = new Color(0.35f, 0.35f, 0.38f);
        static readonly Color BandLocked = new Color(0.2f, 0.7f, 1.0f); // cyan: not confused with yellow/red contact tints

        Renderer _band;      // ratchet band, recolored only when the lock state changes
        bool _lastLocked;

        /// <summary>
        /// Default to the right-hand ID. Runs after the base field initializer (grasper_L), before
        /// AddComponent returns, and serialized values still override it. No Unity API here.
        /// </summary>
        public NeedleDriver() { HandToolId = LibraryIds.NeedleDriverR; }

        public override string DisplayName { get { return "needle driver"; } }
        public override string ActionHelp { get { return "LMB or Space: close and lock jaws / release"; } }

        protected override float JawLength { get { return 0.010f; } }
        protected override float JawOpenAngle { get { return 30f; } }
        protected override float JawSpeed { get { return 10f; } }   // about 0.1 s per full travel
        protected override bool BothJawsMove { get { return false; } }
        // InputMode stays the inherited Toggle: Hold would release on letting go and break the ratchet.

        /// <summary>Ratchet engaged. Exactly the commanded Closed state (flips at once; Jaw catches up).</summary>
        public bool Locked { get { return Closed; } }

        /// <summary>Placeholder for a future needle simulation. Nothing sets it true yet.</summary>
        public bool HoldingNeedle { get; private set; }

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            float l = JawLength;
            float half = JawThickness * 0.5f;

            // Jaw body (tinted by the base for contact feedback). Spans z = -JawTail .. l from the
            // hinge, so the tip is at z = 0 of the tool. Closed, the two faces meet at y = 0.
            GameObject jaw = MakeTipPart(PrimitiveType.Cube, upper ? "JawUpper" : "JawLower", hinge, color);
            jaw.transform.localScale = new Vector3(JawWidth, JawThickness, l + JawTail);
            jaw.transform.localPosition = new Vector3(0f, upper ? half : -half, (l - JawTail) * 0.5f);

            // Carbide insert on the grasping face (not tinted). 0.15 mm proud of the face so it never
            // z-fights; hidden inside the other jaw when closed.
            GameObject insert = MakePart(PrimitiveType.Cube, upper ? "InsertUpper" : "InsertLower", hinge, InsertColor);
            insert.transform.localScale = new Vector3(0.0024f, 0.0002f, 0.0085f);
            insert.transform.localPosition = new Vector3(0f, upper ? -0.00005f : 0.00005f, 0.00525f);
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            float l = JawLength;

            // Clevis (jaw housing): 5 mm across, z = -l-4 mm .. -l. Hides the 4 mm shaft step.
            GameObject clevis = MakePart(PrimitiveType.Cylinder, ModelPrefix + "_clevis", parent, SteelColor);
            clevis.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            clevis.transform.localScale = new Vector3(0.005f, 0.002f, 0.005f);
            clevis.transform.localPosition = new Vector3(0f, 0f, -l - 0.002f);

            // Ratchet band: 5.2 mm across, 2 mm long, z = -l-7 mm .. -l-5 mm. Cyan while locked.
            GameObject band = MakePart(PrimitiveType.Cylinder, ModelPrefix + "_ratchet_band", parent, BandUnlocked);
            band.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            band.transform.localScale = new Vector3(0.0052f, 0.001f, 0.0052f);
            band.transform.localPosition = new Vector3(0f, 0f, -l - 0.006f);
            _band = band.GetComponent<Renderer>();
            _lastLocked = false;
        }

        // Closing on tissue has no closed-list event and there is no needle yet: no state, no log.
        protected override void OnClosedOn(List<AnatomyStructure> between) { }

        // Later: release the needle.
        protected override void OnOpened() { }

        protected override void TickVariant()
        {
            bool locked = Locked;
            if (locked == _lastLocked) return;
            _lastLocked = locked;
            SetBandColor(locked);
        }

        protected override void ResetVariant()
        {
            HoldingNeedle = false;
            _lastLocked = false;
            SetBandColor(false);
        }

        void SetBandColor(bool locked)
        {
            // Null after SetVisual replaces the primitives; then there is no band to color.
            if (_band != null) _band.material.color = locked ? BandLocked : BandUnlocked;
        }
    }
}
