// FenestratedGrasper: atraumatic fenestrated grasping forceps, 5 mm.
//
// Real instrument: 5 mm atraumatic fenestrated grasper, 33-45 cm shaft, ring handles, rotation knob,
// often a ratchet that locks the jaws closed. Each jaw is a solid frame around a window with a lightly
// serrated face; tissue bulges into the window, so it holds with less crush. Double action (both jaws
// move) here. Jaw length 20 mm (listings range 16-40 mm), 25 degrees per jaw when open (16.9 mm tip
// gap). Jaw length, open angle, jaw width, thickness and window size are not from a datasheet: they
// are chosen to fit a 5 mm port (unconfirmed). Serrations are not modelled. No roll (no knob).
//
// Tasks and steps: chole_cvs. Holds the gallbladder fundus (pushed cephalad) or infundibulum (pulled
// lateral and inferior) for retract_gallbladder, and keeps holding while the other hand works
// (clear_triangle, expose_cystic_plate, critical_view). This class only grips and exposes what it
// holds. It never moves or parents anatomy and never decides direction: the main session does the
// retraction, and task code writes step_complete:retract_gallbladder from HeldStructureId plus its
// own angle rule.
//
// Tool ID: grasper_L or grasper_R through HandToolId (both on the contract list, not proposed). Set
// HandToolId before Init. Register it IN PLACE OF Grasper for that hand, never both (duplicate pose
// lines under one ID).
//
// Action input (LMB or Space, VR trigger press edge): one Press per press. Open: the jaws close and
// grip the structure between them (critical first, then lowest ID). Closed: the jaws open and let go.
// The jaws stay closed hands-free until the next press, standing in for the ratchet. ActionHeld is
// ignored.
//
// Events: writes none. critical_contact:<structure_id> comes from InstrumentBase, once per probe entry
// on a critical structure, jaws open or closed (a neck bite that takes the duct or artery writes it,
// as intended). drop is written by the main session after it calls ReleaseHold on a slip. Pose lines
// under grasper_L/R: jaw 1 (open) to 0 (closed), contact from the probe (not forced to the held
// structure), force null. The hold itself is not in telemetry, so anything scored must leave as
// step_complete or drop.
//
// Sources:
//   https://accessgudid.nlm.nih.gov/devices/B382SD7715540320  (5 mm, 45 cm, fenestrated, 40 mm jaw, ratchet)
//   https://pmc.ncbi.nlm.nih.gov/articles/PMC4474255  (fundus traction cephalad)
//   https://sages.org/publications/guidelines/safe-cholecystectomy-multi-society-practice-guideline
//
// Training only, not for clinical use.

using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Atraumatic fenestrated grasper. Closing the jaws on a soft, duct or vessel structure starts a
    /// hold that lasts until the jaws open, ReleaseHold, ResetTool, or the tool is hidden, even if the
    /// probe later loses the overlap. The hold is exposed as state only: HeldStructure,
    /// HeldStructureId, IsHolding, GrabPointWorld. No events of its own; no colliders.
    /// </summary>
    public class FenestratedGrasper : HandedTwoJawInstrument
    {
        // ---- working end, meters (origin = tip, +Z toward the tip, hinge at z = -JawLen) ----
        const float JawLen = 0.020f;        // hinge to tip
        const float OpenAngle = 25f;        // per jaw at Jaw = 1: tip gap 2 * 20 * sin 25 = 16.9 mm
        const float JawWidth = 0.0036f;     // closed pair 3.6 x 3.2 mm fits inside the 4 mm rendered shaft
        const float JawThick = 0.0016f;
        const float RailWidth = 0.0008f;    // >= 0.7 mm so it does not alias in VR
        const float TipBarLen = 0.0025f;
        const float HeelLen = 0.0035f;      // window = 2.0 x 14.0 mm between heel, rails and tip bar

        // Bite probe: covers z -10.5 to -1.5 mm, inside the open gape (half-gap 5.9 mm at z = -6 mm).
        static readonly Vector3 BiteCentre = new Vector3(0f, 0f, -0.006f);
        const float BiteRadius = 0.0045f;

        const float HoldTintAmount = 0.3f;
        static readonly Color PinColor = new Color(0.55f, 0.56f, 0.58f);

        public override string DisplayName { get { return "fenestrated grasper"; } }
        public override string ActionHelp { get { return "LMB or Space: close/open jaws (stays locked closed)"; } }

        protected override float JawLength { get { return JawLen; } }
        protected override float JawOpenAngle { get { return OpenAngle; } }
        // Pinned to the base defaults so a base change cannot alter them: Hold mode would drop the
        // structure the moment the input is let go; Toggle stands in for the ratchet.
        protected override JawInput InputMode { get { return JawInput.Toggle; } }
        protected override bool BothJawsMove { get { return true; } } // double action
        protected override Vector3 ProbeCenter { get { return BiteCentre; } }
        protected override float ProbeRadius { get { return BiteRadius; } }

        // ---- hold state: one reference, never the list passed to OnClosedOn ----
        AnatomyStructure _held;
        Vector3 _grabLocal; // bite centre in the held structure's local space, at the moment of closing

        /// <summary>The structure the jaws hold, or null. Unity null: a destroyed structure reads null.</summary>
        public AnatomyStructure HeldStructure { get { return _held != null ? _held : null; } }
        /// <summary>ID of the held structure, or null when not holding.</summary>
        public string HeldStructureId { get { return _held != null ? _held.Id : null; } }
        public bool IsHolding { get { return _held != null; } }
        /// <summary>
        /// Where the jaws hold the structure, world meters: the bite point carried with the structure.
        /// When not holding, the bite centre between the jaws.
        /// </summary>
        public Vector3 GrabPointWorld
        {
            get { return _held != null ? _held.transform.TransformPoint(_grabLocal) : transform.TransformPoint(ProbeCenter); }
        }

        /// <summary>
        /// Lets go of the held structure and leaves the jaws closed (locked, empty). The main session
        /// calls this when its retraction slips, then writes drop itself. Writes nothing here.
        /// Returns true if something was held.
        /// </summary>
        public bool ReleaseHold()
        {
            bool had = _held != null;
            ClearHold();
            return had;
        }

        // ---- jaw callbacks ----

        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            ClearHold();
            if (between == null) return;

            // Same order as the pose contact: a critical structure first, then the lowest ID (ordinal),
            // so the pick does not depend on the order PhysX returns colliders in.
            AnatomyStructure pick = null;
            for (int i = 0; i < between.Count; i++)
            {
                AnatomyStructure s = between[i];
                if (s == null || string.IsNullOrEmpty(s.Id) || !Graspable(s)) continue;
                if (pick == null
                    || (s.Critical && !pick.Critical)
                    || (s.Critical == pick.Critical && string.CompareOrdinal(s.Id, pick.Id) < 0))
                    pick = s;
            }
            if (pick == null) return; // jaws closed on nothing graspable: closed, empty

            _held = pick;
            // RefreshNow ran in SetClosed, so the pose is where input put the tip this frame.
            _grabLocal = pick.transform.InverseTransformPoint(transform.TransformPoint(ProbeCenter));
        }

        protected override void OnOpened() { ClearHold(); }

        protected override void ResetVariant() { ClearHold(); }

        protected override void TickVariant()
        {
            // Held structure destroyed (case unloaded or reloaded): drop the stale reference.
            // ReferenceEquals first, so frames with nothing held skip Unity's native null check.
            if (!ReferenceEquals(_held, null) && _held == null) ClearHold();
        }

        protected override Color Tint(Color normal)
        {
            return _held != null ? Color.Lerp(normal, Color.green, HoldTintAmount) : normal;
        }

        // SetVisible(false) deactivates the GameObject, so TickVariant stops: a hidden tool holds
        // nothing. Opening clears the hold through OnOpened; ClearHold covers the not-yet-built case.
        void OnDisable()
        {
            SetClosed(false);
            ClearHold();
        }

        void ClearHold()
        {
            _held = null;
            _grabLocal = Vector3.zero;
        }

        /// <summary>Soft tissue, ducts and vessels can be gripped; bone and rigid parts cannot.</summary>
        bool Graspable(AnatomyStructure s)
        {
            switch (s.Tissue)
            {
                case "soft":
                case "duct":
                case "vessel":
                    return true;
                case "bone":
                case "rigid":
                    return false;
                default:
                    Debug.LogError("[" + ToolId + "] structure '" + s.Id + "' has unknown tissue '" + s.Tissue + "', not gripped");
                    return false;
            }
        }

        // ---- visuals: primitives only, all under unscaled parents ----

        /// <summary>
        /// One jaw as a frame with a window: two side rails, a tip bar and a heel. The hinge is unscaled
        /// at z = -JawLen; the tip edge sits at hinge-local z = JawLen, which is the tool origin.
        /// 4 cubes per jaw, 8 in all.
        /// </summary>
        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            float y = upper ? JawThick * 0.5f : -JawThick * 0.5f;
            float railX = (JawWidth - RailWidth) * 0.5f;

            JawPart(hinge, "RailL", new Vector3(RailWidth, JawThick, JawLen), new Vector3(-railX, y, JawLen * 0.5f), color);
            JawPart(hinge, "RailR", new Vector3(RailWidth, JawThick, JawLen), new Vector3(railX, y, JawLen * 0.5f), color);
            JawPart(hinge, "TipBar", new Vector3(JawWidth, JawThick, TipBarLen), new Vector3(0f, y, JawLen - TipBarLen * 0.5f), color);
            JawPart(hinge, "Heel", new Vector3(JawWidth, JawThick, HeelLen), new Vector3(0f, y, HeelLen * 0.5f), color);
        }

        void JawPart(Transform hinge, string partName, Vector3 scale, Vector3 pos, Color color)
        {
            GameObject go = MakeTipPart(PrimitiveType.Cube, partName, hinge, color);
            go.transform.localScale = scale;
            go.transform.localPosition = pos;
        }

        /// <summary>Hinge pin across the jaw heels, on the hinge axis (local X). Not tinted.</summary>
        protected override void BuildExtras(Transform parent, Color color)
        {
            GameObject pin = MakePart(PrimitiveType.Cylinder, "HingePin", parent, PinColor);
            pin.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            pin.transform.localScale = new Vector3(0.0012f, 0.002f, 0.0012f); // 1.2 mm diameter, 4 mm long
            pin.transform.localPosition = new Vector3(0f, 0f, -JawLen);
        }
    }
}
