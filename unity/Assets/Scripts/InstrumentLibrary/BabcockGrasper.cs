using System;
using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// 5 mm laparoscopic Babcock forceps: an atraumatic grasper for bowel, colon, stomach and the
    /// appendix. Each jaw is a fenestrated frame, bowed so that the closed jaws meet only at the heel
    /// and at the broad rounded paddle ends, leaving a window in between. Tissue sits in that window
    /// and bulges through it, so it is held without crushing. Heavy or tense tissue slips out instead
    /// of tearing; this class models slipping only, never tearing, and it is not a dissector.
    ///
    /// Tasks: chole_cvs, as grasper_L for retract_gallbladder (hold the fundus or Hartmann pouch),
    /// then kept closed through clear_triangle, expose_cystic_plate, critical_view, clip_duct,
    /// clip_artery, divide_duct and divide_artery. Offered as a practice alternative to the usual
    /// ratcheted fenestrated or toothed grasper; no source found describes it on the gallbladder.
    /// Its main real uses (appendix, bowel) need structures case_001 does not have. Not for
    /// fls_peg_transfer: library instruments do not grab PegObject.
    ///
    /// Tool ID: grasper_L (default) or grasper_R through HandToolId, set before Init. Both are on the
    /// AGENTS.md 2.3 list, so nothing is proposed and no contract change is needed. It replaces the
    /// stock Grasper on that hand; never register both under one ID.
    ///
    /// Action input (desktop LMB or Space, VR trigger press): toggles the jaws, standing in for the
    /// handle ratchet: one press closes and locks, the next opens. Closing picks the hold from the
    /// structures inside the distal grip probe (critical first, then lowest ID; bone and rigid are
    /// never held). The hold lasts while the jaws stay closed, the structure exists, and it has not
    /// been out of the grip probe for more than SlipGraceS. After a slip the jaws stay closed and
    /// empty, like a locked ratchet, and grip nothing until reopened. A hold is not exclusive: two
    /// atraumatic graspers may hold one structure (hand-over-hand running of the bowel). The anatomy
    /// is never moved or parented here.
    ///
    /// Hold API (same names as the library FenestratedGrasper, so task code can treat both alike):
    /// HeldStructure, HeldStructureId, IsHolding, GrabPointWorld, ReleaseHold(); plus HoldLost for the
    /// slip this class detects itself.
    ///
    /// Events: writes none. critical_contact:&lt;structure_id&gt; comes from InstrumentBase, once per
    /// probe entry onto a critical structure while a task runs, jaws open or closed. No cut, clip_placed,
    /// drop or step_complete. The owning task reads HeldStructureId (for example gallbladder for
    /// retract_gallbladder) and HoldLost, and writes drop or step_complete itself if C agrees.
    /// Pose lines: jaw 1 open, 0 closed; contact from the probe; force null.
    ///
    /// Sizes: 31 mm jaws (one manufacturer's 5 mm model); 22 degrees per jaw (about 23 mm tip gap),
    /// bow height, rail and paddle sizes are estimates from the 5 mm port, not measured.
    /// Sources:
    ///   https://storage.mtender.gov.md/get/b7c8c604-18ee-458c-8363-5abbceb437fd-1728289036371
    ///     (manufacturer hand-instrument catalog excerpt: 5 mm Babcock with 31 mm jaws, paddle ends,
    ///     ratchet handles, 250/330/430 mm inserts)
    ///   https://www.laparoscopyhospital.com/operative-steps-of-laparoscopic-appendectomy.php
    ///     (atraumatic Babcock-type grasper through the right upper port holds the appendix at its tip)
    /// Training only, not for clinical use.
    /// </summary>
    public class BabcockGrasper : HandedTwoJawInstrument
    {
        /// <summary>
        /// How long the held structure may be out of the grip probe before it has slipped out, seconds.
        /// Reuses the chole_cvs contact debounce; not clinically derived.
        /// </summary>
        public const float SlipGraceS = 0.25f;

        /// <summary>
        /// Raised once when a hold ends while the jaws stay closed: the structure left the grip for longer
        /// than SlipGraceS, or it was destroyed (for example a tube split by a cut; the reference is then
        /// Unity-null, but its Id field still reads). Never raised for opening, reset, ReleaseHold or
        /// hiding the tool.
        /// The hold is already cleared when it is raised.
        /// </summary>
        public static event Action<BabcockGrasper, AnatomyStructure> HoldLost;

        /// <summary>ID of the structure held since the jaws closed on it, or null.</summary>
        public string HeldStructureId { get; private set; }
        /// <summary>The held structure, or null. Reads Unity-null for at most one frame after it is destroyed.</summary>
        public AnatomyStructure HeldStructure { get; private set; }
        /// <summary>True while the jaws hold a structure that still exists.</summary>
        public bool IsHolding { get { return HeldStructure != null; } }
        /// <summary>
        /// Where the jaws hold the structure, world meters: the grip point at closing, carried with the
        /// structure. When not holding, the grip probe centre. Read-only; nothing is moved here.
        /// </summary>
        public Vector3 GrabPointWorld
        {
            get
            {
                AnatomyStructure held = HeldStructure;
                return held != null ? held.transform.TransformPoint(_grabLocal) : transform.TransformPoint(GripCenter);
            }
        }

        /// <summary>
        /// Lets go of the held structure and leaves the jaws closed (locked, empty), without HoldLost.
        /// For the main session's own slip rule; it writes drop itself if C agrees. Writes nothing here.
        /// Returns true if something was held.
        /// </summary>
        public bool ReleaseHold()
        {
            bool had = HeldStructure != null;
            ClearHold();
            return had;
        }

        // ---- real-instrument dimensions, meters (hinge space: jaw runs along +Z from hinge to tip) ----
        const float JawLen = 0.031f;         // 5 mm model, one manufacturer
        const float OpenAngleDeg = 22f;      // per jaw, estimate: tip gap 2 x 31 x sin 22 = 23 mm

        const float HeelWidth = 0.0040f;
        const float HeelThick = 0.0010f;
        const float HeelLen = 0.0035f;

        const float RailW = 0.0007f;         // square rails, thinner aliases in VR
        const float RailX = 0.0017f;         // window between rails: 2 x (1.7 - 0.35) = 2.7 mm
        // Proximal rails bow outward, distal rails curve back in; they meet at z ~16 mm, 1.7 mm off axis,
        // so the closed jaws leave a 2.7 mm gap mid-jaw and touch only at heel and paddle.
        const float ProxRailLen = 0.0131f;
        const float ProxRailY = 0.0011f;
        const float ProxRailZ = 0.0095f;
        const float ProxRailTiltDeg = 5.3f;
        const float DistRailLen = 0.0101f;
        const float DistRailY = 0.00115f;
        const float DistRailZ = 0.021f;
        const float DistRailTiltDeg = 6.3f;

        const float PaddleWidth = 0.0044f;   // broad rounded end, slightly wider than the 4 mm frame
        const float PaddleThick = 0.0012f;
        const float PaddleLen = 0.0070f;     // front reaches the tip at z = JawLen

        // Grip probe over the distal 10 mm of the jaws (paddles), out to the tip at z = 0.
        static readonly Vector3 GripCenter = new Vector3(0f, 0f, -0.005f);
        const float GripRadius = 0.005f;

        // One slow frame alone must not use up the slip grace (needs at least 3 frames out of the grip).
        const float MaxSlipStepS = 0.1f;

        static readonly Color HoldColor = new Color(0.2f, 0.85f, 0.4f);
        static readonly Color PinColor = new Color(0.75f, 0.76f, 0.78f);

        float _lostFor;
        Vector3 _grabLocal; // grip probe centre in the held structure's local space, at closing

        public override string DisplayName { get { return "Babcock grasper"; } }
        public override string ActionHelp { get { return "LMB or Space: close/open Babcock (atraumatic hold)"; } }

        protected override float JawLength { get { return JawLen; } }
        protected override float JawOpenAngle { get { return OpenAngleDeg; } }
        // The inherited probe (z -12.4 mm, r 4 mm) misses the paddles where a Babcock grips.
        protected override Vector3 ProbeCenter { get { return GripCenter; } }
        protected override float ProbeRadius { get { return GripRadius; } }
        // Pinned to the base default (as in FenestratedGrasper): Toggle is the ratchet, and the
        // "closed and empty after a slip until the next press" rule depends on it.
        protected override JawInput InputMode { get { return JawInput.Toggle; } }
        // JawSpeed 8 (1 to 0 in 0.125 s) and BothJawsMove true stay at the base defaults.

        // ---- hold logic ----

        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            ClearHold();
            if (between == null) return;

            // Same order as the pose-line contact (critical first, then lowest ordinal ID), so the hold
            // and the contact agree at closing and a grasp on a critical tube is never hidden.
            AnatomyStructure pick = null;
            for (int i = 0; i < between.Count; i++)
            {
                AnatomyStructure s = between[i];
                if (s == null || string.IsNullOrEmpty(s.Id) || !Holdable(s)) continue;
                if (pick == null
                    || (s.Critical && !pick.Critical)
                    || (s.Critical == pick.Critical && string.CompareOrdinal(s.Id, pick.Id) < 0))
                    pick = s;
            }
            if (pick == null) return; // closed on nothing holdable: jaws closed and empty

            HeldStructure = pick;     // the structure only; the list is reused by the base
            HeldStructureId = pick.Id;
            _lostFor = 0f;
            // RefreshNow ran in SetClosed, so the pose is where input put the tip this frame.
            _grabLocal = pick.transform.InverseTransformPoint(transform.TransformPoint(GripCenter));
        }

        // Opening on purpose, reset and hiding are not slips: clear without HoldLost.
        protected override void OnOpened() { ClearHold(); }
        protected override void ResetVariant() { ClearHold(); }
        // A hidden tool stops LateUpdate, so TickVariant could not clear a stale hold later.
        void OnDisable() { ClearHold(); }

        protected override void TickVariant()
        {
            AnatomyStructure held = HeldStructure;
            if (ReferenceEquals(held, null)) return;
            if (!Closed) { ClearHold(); return; }          // defensive: holds exist only while closed

            if (held == null) { LoseHold(held); return; }  // destroyed (Unity fake-null)

            if (InGrip(held)) { _lostFor = 0f; return; }
            _lostFor += Mathf.Min(Time.unscaledDeltaTime, MaxSlipStepS);
            if (_lostFor > SlipGraceS) LoseHold(held);     // slipped out; jaws stay closed and empty
        }

        protected override Color Tint(Color normal)
        {
            // Hold colour only while the held non-critical structure is the pose contact. Any critical
            // structure under the probe becomes the contact, so the base red always wins, and the colour
            // drops back while the grip is slipping.
            AnatomyStructure held = HeldStructure;
            if (held != null && !held.Critical && string.Equals(Contact, HeldStructureId, StringComparison.Ordinal))
                return HoldColor;
            return normal;
        }

        bool InGrip(AnatomyStructure held)
        {
            // Touching is the base's dictionary key collection: Contains is O(1) and allocates nothing.
            ICollection<AnatomyStructure> keys = Touching as ICollection<AnatomyStructure>;
            if (keys != null) return keys.Contains(held);
            foreach (AnatomyStructure s in Touching) if (s == held) return true;
            return false;
        }

        void LoseHold(AnatomyStructure held)
        {
            ClearHold();
            Action<BabcockGrasper, AnatomyStructure> handler = HoldLost;
            if (handler != null) handler(this, held);
        }

        void ClearHold()
        {
            HeldStructure = null;
            HeldStructureId = null;
            _lostFor = 0f;
            _grabLocal = Vector3.zero;
        }

        bool Holdable(AnatomyStructure s)
        {
            string tissue = s.Tissue;
            if (tissue == "bone" || tissue == "rigid") return false;
            if (tissue != "soft" && tissue != "duct" && tissue != "vessel")
                Debug.LogWarning("[" + ToolId + "] unknown tissue '" + tissue + "' on " + s.Id + ", held as soft tissue");
            return true;
        }

        // ---- visuals: bowed fenestrated frame with a rounded paddle end, 6 tinted parts per jaw ----

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            // Every part is a direct child of the unscaled hinge, so rotated, scaled parts never shear.
            // Euler(-a, 0, 0) tilts +Z toward +Y, the same convention as the jaw opening.
            float s = upper ? 1f : -1f;

            Part(hinge, PrimitiveType.Cube, "Heel", color,
                new Vector3(HeelWidth, HeelThick, HeelLen),
                new Vector3(0f, s * HeelThick * 0.5f, HeelLen * 0.5f), Quaternion.identity);

            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * RailX;
                Part(hinge, PrimitiveType.Cube, side < 0 ? "RailProximalL" : "RailProximalR", color,
                    new Vector3(RailW, RailW, ProxRailLen),
                    new Vector3(x, s * ProxRailY, ProxRailZ), Quaternion.Euler(-s * ProxRailTiltDeg, 0f, 0f));
                Part(hinge, PrimitiveType.Cube, side < 0 ? "RailDistalL" : "RailDistalR", color,
                    new Vector3(RailW, RailW, DistRailLen),
                    new Vector3(x, s * DistRailY, DistRailZ), Quaternion.Euler(s * DistRailTiltDeg, 0f, 0f));
            }

            // Inner face at y = 0, so the paddles meet at Jaw 0; front at z = JawLen, the tip.
            Part(hinge, PrimitiveType.Sphere, "Paddle", color,
                new Vector3(PaddleWidth, PaddleThick, PaddleLen),
                new Vector3(0f, s * PaddleThick * 0.5f, JawLen - PaddleLen * 0.5f), Quaternion.identity);
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // Init runs this once, after naming the GameObject by ToolId.
            if (HandToolId != Ids.GrasperL && HandToolId != Ids.GrasperR)
                Debug.LogError("[BabcockGrasper] HandToolId must be " + Ids.GrasperL + " or " + Ids.GrasperR
                               + ", got '" + HandToolId + "'; set it before Init");

            // Hinge pin across the jaws (axis along local X), steel, not tinted.
            GameObject pin = MakePart(PrimitiveType.Cylinder, "HingePin", parent, PinColor);
            pin.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            pin.transform.localScale = new Vector3(0.0012f, 0.0022f, 0.0012f);
            pin.transform.localPosition = new Vector3(0f, 0f, -JawLen);
        }

        void Part(Transform parent, PrimitiveType type, string partName, Color color,
                  Vector3 scale, Vector3 position, Quaternion rotation)
        {
            GameObject go = MakeTipPart(type, partName, parent, color);
            go.transform.localScale = scale;
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
        }
    }
}
