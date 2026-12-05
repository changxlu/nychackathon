// NeedleDriver: laparoscopic needle driver (needle holder) for intracorporeal suturing.
//
// Real instrument: a reusable 5 mm laparoscopic needle holder, about 30-33 cm working length,
// with short, stiff, blunt jaws carrying a serrated tungsten-carbide insert, single action (one
// jaw fixed on the shaft axis), and a handle ratchet that keeps the jaws clamped on a curved
// needle with no grip force. Squeezing engages the ratchet; a second squeeze (or the release
// lever) frees it. The jaws are traumatic to tissue: a driver should not grasp ducts or vessels.
//
// Tasks and steps: intended for FLS Task 5, intracorporeal suturing (two needle drivers, 2-0 silk
// on a 26 mm half-circle taper needle). No current task uses it: fls_peg_transfer and
// fls_pattern_cut use graspers and scissors, and no chole_cvs step (retract_gallbladder ...
// divide_artery) involves suturing, so in case_001 it can only produce critical_contact. A
// suturing task ID (C) and needle or knot events (B, contract change) do not exist yet.
//
// Tool ID: needle_driver_R by default (LibraryIds.NeedleDriverR); set HandToolId to
// needle_driver_L BEFORE Init for the left hand. Both IDs are PROPOSED, not on the AGENTS.md 2.3
// list: they need the owner's approval (contract change). Until then TelemetryHub.RegisterTool
// refuses them (no pose lines), InstrumentRack cannot equip the tool, and a critical_contact from
// InstrumentBase is written without a tool field and logs an error each time.
//
// Action input (LMB or Space on desktop; VR must call Press once per trigger rising edge, never on
// release): Toggle, the ratchet. Press 1 closes and locks the jaws (Locked = true, Jaw animates to
// 0 in about 0.1 s). Press 2 releases them (Locked = false, Jaw animates to 1). Holding or letting
// go of the input changes nothing. A band behind the jaws turns cyan while locked.
//
// Events: writes none itself (no LogCut, no LogEvent). critical_contact:<structure_id> is written
// only by InstrumentBase, once per contact entry with a critical structure while a task runs.
// Closing on tissue has no closed-list event, so nothing is written for it. HoldingNeedle is a
// placeholder that stays false until a needle simulation exists.
//
// Limits: the jaws have no collider and never move anatomy. InstrumentBase gives the tool no roll
// around the shaft (LookRotation with world up), so the wrist rotation that drives a real needle
// cannot be done yet; the jaws always open in the vertical plane.
//
// Sources:
//   https://www.flsprogram.org/wp-content/uploads/2025/02/FLS-Remote-Testing-Materials-Supplies-2025.pdf
//   https://www.uhn.ca/Education/About-Us/Portfolios/Centres-of-Excellence/Temerty_Chang_Telesimulation_Centre/FLS/Pages/skills_modules_tasks.aspx
//   https://sites.uw.edu/uwgensurgtechskills/basic-laparoscopic-skills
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
        // ---- geometry, meters (local to the tip, +Z toward the tip) ----
        const float JawWidth = 0.0030f;       // X, each jaw
        const float JawThickness = 0.0010f;   // Y, each jaw; closed pair is 3.0 x 2.0 mm, fits a 5 mm clevis
        const float JawTail = 0.001f;         // jaw runs this far behind the hinge, inside the clevis

        const float InsertWidth = 0.0024f;
        const float InsertThickness = 0.0002f;
        const float InsertProud = 0.00015f;   // insert face past the jaw face: never coplanar
        const float InsertBackGap = 0.001f;   // insert starts this far ahead of the hinge
        const float InsertTipGap = 0.0005f;   // and stops this far short of the tip

        const float ClevisDiameter = 0.005f;  // the real 5 mm working end; hides the 4 mm shaft step
        const float ClevisLength = 0.004f;
        const float ClevisLead = 0.0001f;     // front face 0.1 mm ahead of the shaft cap: no z-fighting

        const float BandDiameter = 0.0052f;   // proud of shaft and clevis: never coplanar
        const float BandLength = 0.002f;
        const float BandBehindHinge = 0.006f; // band centre, behind the hinge

        static readonly Color InsertColor = new Color(0.25f, 0.25f, 0.27f);
        static readonly Color SteelColor = new Color(0.62f, 0.63f, 0.66f);
        static readonly Color BandUnlocked = new Color(0.35f, 0.35f, 0.38f);
        static readonly Color BandLocked = new Color(0.2f, 0.7f, 1.0f); // cyan: not the yellow or red contact tints

        Renderer _band;      // ratchet band, recolored only when the lock state changes
        bool _lastLocked;

        /// <summary>
        /// Default to the right-hand ID. Acts as a field default: runs after the base initializer
        /// (grasper_L), before AddComponent returns (InstrumentRack compares ToolId right after it),
        /// and serialized or inspector values still override it. No Unity API here.
        /// </summary>
        public NeedleDriver() { HandToolId = LibraryIds.NeedleDriverR; }

        public override string DisplayName { get { return "needle driver"; } }
        public override string ActionHelp { get { return "LMB or Space: close and lock jaws / release"; } }

        protected override float JawLength { get { return 0.010f; } }
        protected override float JawOpenAngle { get { return 30f; } } // about 5 mm opening at the tip
        protected override float JawSpeed { get { return 10f; } }     // about 0.1 s per full travel
        protected override bool BothJawsMove { get { return false; } } // single action: lower jaw fixed
        // Toggle is the ratchet. Hold would release on letting go and break it.
        protected override JawInput InputMode { get { return JawInput.Toggle; } }

        /// <summary>Ratchet engaged. Exactly the commanded Closed state (flips at once; Jaw catches up).</summary>
        public bool Locked { get { return Closed; } }

        /// <summary>Placeholder for a future needle simulation. Nothing sets it true yet.</summary>
        public bool HoldingNeedle { get; private set; }

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            float l = JawLength;
            float side = upper ? 1f : -1f;
            string prefix = ModelPrefix + (upper ? "_jaw_left" : "_jaw_right");

            // Jaw body, tinted by the base (yellow on contact, red on critical contact). Spans
            // z = -JawTail .. l from the hinge, so the tip is at z = 0 of the tool and no crack shows
            // at the hinge when the upper jaw opens. Closed, the two faces meet at y = 0.
            GameObject jaw = MakeTipPart(PrimitiveType.Cube, prefix + "_body", hinge, color);
            jaw.transform.localScale = new Vector3(JawWidth, JawThickness, l + JawTail);
            jaw.transform.localPosition = new Vector3(0f, side * JawThickness * 0.5f, (l - JawTail) * 0.5f);

            // Carbide insert on the gripping face (not tinted): visible when open, hidden inside the
            // other jaw when closed.
            float insertLength = l - InsertBackGap - InsertTipGap;
            GameObject insert = MakePart(PrimitiveType.Cube, prefix + "_insert", hinge, InsertColor);
            insert.transform.localScale = new Vector3(InsertWidth, InsertThickness, insertLength);
            insert.transform.localPosition = new Vector3(0f, side * (InsertThickness * 0.5f - InsertProud),
                                                         InsertBackGap + insertLength * 0.5f);
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            float l = JawLength;
            string prefix = ModelPrefix;

            // Clevis (jaw housing): z = -l - 4 mm .. -l, nudged forward by ClevisLead so its front face
            // is not coplanar with the shaft cap.
            GameObject clevis = MakePart(PrimitiveType.Cylinder, prefix + "_clevis", parent, SteelColor);
            clevis.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            clevis.transform.localScale = new Vector3(ClevisDiameter, ClevisLength * 0.5f, ClevisDiameter);
            clevis.transform.localPosition = new Vector3(0f, 0f, -l - ClevisLength * 0.5f + ClevisLead);

            // Ratchet band: a visible stand-in for the handle ratchet, z = -l - 7 mm .. -l - 5 mm.
            GameObject band = MakePart(PrimitiveType.Cylinder, prefix + "_ratchet_band", parent, BandUnlocked);
            band.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            band.transform.localScale = new Vector3(BandDiameter, BandLength * 0.5f, BandDiameter);
            band.transform.localPosition = new Vector3(0f, 0f, -l - BandBehindHinge);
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
