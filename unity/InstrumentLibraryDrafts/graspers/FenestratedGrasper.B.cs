using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// 5 mm atraumatic fenestrated grasping forceps. Each jaw is a solid frame around a window, so
    /// tissue bulges into the window and is held with less crush. Used in laparoscopic
    /// cholecystectomy (task chole_cvs) to hold the gallbladder fundus or infundibulum during
    /// retract_gallbladder and while the other hand works (clear_triangle, expose_cystic_plate,
    /// critical_view). Which way to pull is the main session's and C's job, not this class's.
    ///
    /// Tool ID: grasper_L or grasper_R through HandToolId (set before Init). Both are on the
    /// AGENTS.md 2.3 list, so no new ID is proposed. It replaces the plain grasper for that hand;
    /// never register both under the same ID.
    ///
    /// Action input (LMB or Space, VR trigger press): toggles the jaws, standing in for the ratchet,
    /// so they stay closed hands-free. Closing on a structure starts holding it: HeldStructure and
    /// HeldStructureId stay set until the jaws open, ReleaseHold, ResetTool, or the tool is hidden,
    /// even if the probe later loses the overlap. The anatomy is never moved or parented here.
    ///
    /// Events: writes none itself. critical_contact:&lt;id&gt; comes from InstrumentBase, once per
    /// probe entry on a critical structure, jaws open or closed. drop and
    /// step_complete:retract_gallbladder belong to the main session and task code (hold state is
    /// not in telemetry, so anything scored must leave as one of those events). Pose lines carry
    /// Jaw (1 open, 0 closed), Contact from the probe and Force null.
    ///
    /// Sizes: 20 mm jaw, 25 degree opening per jaw (17 mm tip gap), window 2 x 14 mm; jaw length is
    /// a choice within the 16-40 mm range seen on device listings, opening angle and frame sizes are
    /// derived from the 5 mm port, not from a datasheet.
    /// Sources:
    ///   https://accessgudid.nlm.nih.gov/devices/B382SD7715540320 (5 mm fenestrated, 40 mm jaw, ratchet)
    ///   https://sages.org/publications/guidelines/safe-cholecystectomy-multi-society-practice-guideline
    ///   https://pmc.ncbi.nlm.nih.gov/articles/PMC4474255 (fundus cephalad traction)
    /// Training only, not for clinical use.
    /// </summary>
    public class FenestratedGrasper : HandedTwoJawInstrument
    {
        // Jaw frame, meters. Closed pair is 3.6 x 3.2 mm, inside the 4 mm rendered shaft.
        const float JawLen = 0.020f;
        const float JawWidth = 0.0036f;
        const float JawThick = 0.0016f;
        const float RailWidth = 0.0008f;   // under ~0.7 mm aliases in VR
        const float TipBarLen = 0.0025f;
        const float HeelLen = 0.0035f;
        const float HoldTintBlend = 0.3f;

        static readonly Color PinColor = new Color(0.75f, 0.76f, 0.78f);

        AnatomyStructure _held;
        Vector3 _grabLocal; // grab point in the held structure's local space

        public override string DisplayName { get { return "fenestrated grasper"; } }
        public override string ActionHelp { get { return "LMB or Space: close/open jaws (stays locked closed)"; } }

        protected override float JawLength { get { return JawLen; } }
        protected override float JawOpenAngle { get { return 25f; } }
        // Pinned: Hold mode would drop the structure the moment the input is let go.
        protected override JawInput InputMode { get { return JawInput.Toggle; } }
        // Covers z -10.5 to -1.5 mm, inside the open gape (half-gap about 5.9 mm there).
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.006f); } }
        protected override float ProbeRadius { get { return 0.0045f; } }

        // ---- hold state (read by the main session; not in telemetry) ----

        /// <summary>The structure held since the jaws closed on it, or null. A destroyed structure reads null.</summary>
        public AnatomyStructure HeldStructure { get { return _held != null ? _held : null; } }
        /// <summary>ID of the held structure, or null when not holding.</summary>
        public string HeldStructureId { get { return _held != null ? _held.Id : null; } }
        public bool IsHolding { get { return _held != null; } }
        /// <summary>
        /// World point where the jaws bit the held structure; follows the structure if it moves.
        /// When not holding: the jaw grip point (probe centre) in world space.
        /// </summary>
        public Vector3 GrabPointWorld
        {
            get
            {
                return _held != null ? _held.transform.TransformPoint(_grabLocal)
                                     : transform.TransformPoint(ProbeCenter);
            }
        }

        /// <summary>
        /// Lets go of the held structure but leaves the jaws closed (the main session calls this when
        /// its retraction slips, then writes drop itself). True if something was held.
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

            // Same order as the pose contact: critical first, then lowest ID (ordinal), so the pick
            // does not depend on the order PhysX returns colliders in.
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
            if (pick == null) return; // closed on nothing graspable: jaws closed, nothing held

            _held = pick;
            _grabLocal = pick.transform.InverseTransformPoint(transform.TransformPoint(ProbeCenter));
        }

        protected override void OnOpened() { ClearHold(); }

        protected override void ResetVariant() { ClearHold(); }

        protected override void TickVariant()
        {
            // Held structure destroyed (case reloaded): drop the stale reference.
            if (!ReferenceEquals(_held, null) && _held == null) ClearHold();
        }

        // A hidden tool holds nothing.
        void OnDisable()
        {
            SetClosed(false);
            ClearHold();
        }

        protected override Color Tint(Color normal)
        {
            return _held != null ? Color.Lerp(normal, Color.green, HoldTintBlend) : normal;
        }

        void ClearHold()
        {
            _held = null;
            _grabLocal = Vector3.zero;
        }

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
                    Debug.LogError("[" + ToolId + "] unknown tissue '" + s.Tissue + "' on " + s.Id + ", not held");
                    return false;
            }
        }

        // ---- visuals: frame of two side rails, a tip bar and a heel, leaving the window open ----

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            // Hinge is unscaled at z = -JawLen; the jaw runs toward +Z so its tip edge is at the tool origin.
            float y = upper ? JawThick * 0.5f : -JawThick * 0.5f;
            float railX = (JawWidth - RailWidth) * 0.5f;
            Cube(hinge, "RailL", color, new Vector3(RailWidth, JawThick, JawLen), new Vector3(-railX, y, JawLen * 0.5f));
            Cube(hinge, "RailR", color, new Vector3(RailWidth, JawThick, JawLen), new Vector3(railX, y, JawLen * 0.5f));
            Cube(hinge, "TipBar", color, new Vector3(JawWidth, JawThick, TipBarLen), new Vector3(0f, y, JawLen - TipBarLen * 0.5f));
            Cube(hinge, "Heel", color, new Vector3(JawWidth, JawThick, HeelLen), new Vector3(0f, y, HeelLen * 0.5f));
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // Hinge pin across the jaws (axis along local X), not tinted.
            GameObject pin = MakePart(PrimitiveType.Cylinder, "HingePin", parent, PinColor);
            pin.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            pin.transform.localScale = new Vector3(0.0012f, 0.002f, 0.0012f);
            pin.transform.localPosition = new Vector3(0f, 0f, -JawLen);
        }

        void Cube(Transform parent, string partName, Color color, Vector3 scale, Vector3 position)
        {
            GameObject go = MakeTipPart(PrimitiveType.Cube, partName, parent, color);
            go.transform.localScale = scale;
            go.transform.localPosition = position;
        }
    }
}
