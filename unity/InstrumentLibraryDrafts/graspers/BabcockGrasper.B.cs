using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Laparoscopic Babcock forceps (5 mm): an atraumatic grasper with broad, rounded paddle ends on
    /// fenestrated frames. The jaws are bowed, so when closed they meet only at the heel and the distal
    /// paddles and leave a window between them; tissue sits in the window and is held without crushing.
    /// Real use is bowel, colon, stomach and the appendix (held at its tip in appendectomy).
    ///
    /// Tasks: chole_cvs, as grasper_L for retract_gallbladder (hold the fundus or Hartmann pouch), then
    /// held through clear_triangle, expose_cystic_plate, critical_view, clip_duct, clip_artery,
    /// divide_duct and divide_artery. Offered as a practice alternative to the usual ratcheted
    /// fenestrated or toothed grasper. Not for fls_peg_transfer (library tools never grab PegObject).
    ///
    /// Tool ID: grasper_L (default) or grasper_R through HandToolId, set before Init. Both IDs are on
    /// the AGENTS.md 2.3 list, so nothing is proposed and no contract change is needed. It replaces the
    /// stock grasper on that hand; never register both under one ID.
    ///
    /// Action input (desktop LMB or Space, VR trigger press): toggles the jaws, standing in for the
    /// handle ratchet. One press closes and locks, the next press opens. Closing picks the hold from
    /// the structures under the probe (critical first, then lowest ID, skipping bone and rigid). The
    /// hold lasts while the jaws stay closed, the structure exists, and it has not been out of the
    /// probe for more than 0.25 s. A lost hold raises HoldLost; the jaws stay closed and empty until
    /// the next press. Opening, ResetTool or hiding the tool clears the hold without HoldLost. The
    /// anatomy is never moved or parented here.
    ///
    /// Events: writes none itself. critical_contact:&lt;structure_id&gt; is written by InstrumentBase once
    /// per probe entry onto a critical structure while a task runs (open or closed jaws). No cut,
    /// clip_placed, drop or step_complete here: the owning task reads HeldStructureId and HoldLost and
    /// writes those. Pose lines: jaw 1 open, 0 closed; contact from the probe; force null.
    ///
    /// Sizes: 31 mm jaws (5 mm model, one manufacturer catalog); 22 degrees per jaw (about 23 mm tip
    /// gap), bow, rail and paddle sizes are estimates within the 5 mm channel, not measured.
    /// Sources:
    ///   https://storage.mtender.gov.md/get/b7c8c604-18ee-458c-8363-5abbceb437fd-1728289036371 (hand instrument catalog excerpt: 5 mm Babcock, 31 mm jaws, paddle design, ratchet)
    ///   https://www.laparoscopyhospital.com/operative-steps-of-laparoscopic-appendectomy.php (atraumatic Babcock-type grasper holds the appendix)
    /// Training only, not for clinical use.
    /// </summary>
    public class BabcockGrasper : HandedTwoJawInstrument
    {
        const float JawLen = 0.031f;
        /// <summary>Seconds the held structure may be out of the probe before the hold slips.</summary>
        const float SlipGraceS = 0.25f;

        static readonly Color HoldColor = new Color(0.2f, 0.85f, 0.4f);
        static readonly Color PinColor = new Color(0.75f, 0.76f, 0.78f);

        /// <summary>
        /// Raised once when a hold is lost while the jaws stay closed: the structure left the probe for
        /// more than 0.25 s, or it was destroyed (then it reads == null, but its Id field is readable).
        /// Never raised for opening the jaws on purpose, ResetTool or hiding the tool.
        /// </summary>
        public static event Action<BabcockGrasper, AnatomyStructure> HoldLost;

        /// <summary>ID of the structure held since the jaws closed on it, or null.</summary>
        public string HeldStructureId { get; private set; }
        /// <summary>The held structure, or null. A destroyed structure reads null until the next frame clears it.</summary>
        public AnatomyStructure HeldStructure { get; private set; }

        float _lostFor; // seconds the held structure has been out of the probe

        public override string DisplayName { get { return "Babcock grasper"; } }
        public override string ActionHelp { get { return "LMB or Space: close/open Babcock (atraumatic hold)"; } }

        protected override float JawLength { get { return JawLen; } }
        protected override float JawOpenAngle { get { return 22f; } }
        // Toggle is the ratchet: the hold logic assumes the jaws stay closed after the input is let go.
        protected override JawInput InputMode { get { return JawInput.Toggle; } }
        // Distal 10 mm of the jaws, where the paddles grip, out to the tip at z = 0. Fixed size: it does
        // not grow with the jaw opening, so closing and critical_contact stay deterministic.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.005f); } }
        protected override float ProbeRadius { get { return 0.005f; } }

        // ---- hold logic ----

        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            ClearHold();
            if (between == null) return;

            // Same order as InstrumentBase's pose contact (critical first, then lowest ID, ordinal), so
            // the pose-line contact and the hold agree at closing and a grasp on a critical tube shows.
            AnatomyStructure pick = null;
            for (int i = 0; i < between.Count; i++)
            {
                AnatomyStructure s = between[i];
                if (s == null || string.IsNullOrEmpty(s.Id) || s.Tissue == "bone" || s.Tissue == "rigid") continue;
                if (pick == null
                    || (s.Critical && !pick.Critical)
                    || (s.Critical == pick.Critical && string.CompareOrdinal(s.Id, pick.Id) < 0))
                    pick = s;
            }
            if (pick == null) return; // closed on nothing graspable: jaws closed and empty

            HeldStructure = pick;     // keep the structure, never the reused list
            HeldStructureId = pick.Id;
            _lostFor = 0f;
        }

        protected override void OnOpened() { ClearHold(); }

        protected override void ResetVariant() { ClearHold(); }

        // A hidden tool stops LateUpdate, so the hold could never slip: clear it now.
        void OnDisable() { ClearHold(); }

        protected override void TickVariant()
        {
            if (ReferenceEquals(HeldStructure, null)) return; // not holding
            if (!Closed) { ClearHold(); return; }              // defensive: OnOpened already cleared it

            AnatomyStructure held = HeldStructure;
            if (held == null) { LoseHold(held); return; }      // destroyed, e.g. a tube split by a cut

            if (IsTouching(held)) { _lostFor = 0f; return; }
            _lostFor += Time.unscaledDeltaTime;                // same clock as the jaw
            if (_lostFor > SlipGraceS) LoseHold(held);
        }

        // Holding colour only while the probe is on the held (non-critical) structure or on nothing:
        // any critical structure under the probe would be the base contact, so its red always wins.
        protected override Color Tint(Color normal)
        {
            AnatomyStructure held = HeldStructure;
            if (held == null || held.Critical) return normal;
            string contact = Contact;
            return contact == null || contact == HeldStructureId ? HoldColor : normal;
        }

        bool IsTouching(AnatomyStructure s)
        {
            IEnumerable<AnatomyStructure> touching = Touching;
            // InstrumentBase exposes dictionary keys: a key lookup with no allocation.
            ICollection<AnatomyStructure> set = touching as ICollection<AnatomyStructure>;
            if (set != null) return set.Contains(s);
            foreach (AnatomyStructure t in touching) if (t == s) return true;
            return false;
        }

        void LoseHold(AnatomyStructure held)
        {
            ClearHold(); // state is consistent before any handler runs
            Action<BabcockGrasper, AnatomyStructure> handler = HoldLost;
            if (handler != null) handler(this, held);
        }

        void ClearHold()
        {
            HeldStructure = null;
            HeldStructureId = null;
            _lostFor = 0f;
        }

        // ---- visuals: bowed fenestrated jaw with a rounded paddle end ----
        // Hinge-local: the unscaled hinge sits at z = -JawLen; the jaw runs along +Z to the tip (z = JawLen).
        // Every part is parented straight to the hinge (no nesting, so no shear from scaled parents).

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            float s = upper ? 1f : -1f;

            Part(hinge, PrimitiveType.Cube, "Heel", color,
                 new Vector3(0.0040f, 0.0010f, 0.0035f), new Vector3(0f, s * 0.0005f, 0.00175f), 0f);

            // Proximal rails bow outward (Euler(-a, 0, 0) tilts +Z toward +Y, as in the base ApplyJaw).
            Part(hinge, PrimitiveType.Cube, "RailProxL", color,
                 new Vector3(0.0007f, 0.0007f, 0.0131f), new Vector3(-0.0017f, s * 0.0011f, 0.0095f), -s * 5.3f);
            Part(hinge, PrimitiveType.Cube, "RailProxR", color,
                 new Vector3(0.0007f, 0.0007f, 0.0131f), new Vector3(0.0017f, s * 0.0011f, 0.0095f), -s * 5.3f);

            // Distal rails curve back in to the paddle.
            Part(hinge, PrimitiveType.Cube, "RailDistL", color,
                 new Vector3(0.0007f, 0.0007f, 0.0101f), new Vector3(-0.0017f, s * 0.00115f, 0.021f), s * 6.3f);
            Part(hinge, PrimitiveType.Cube, "RailDistR", color,
                 new Vector3(0.0007f, 0.0007f, 0.0101f), new Vector3(0.0017f, s * 0.00115f, 0.021f), s * 6.3f);

            // Rounded paddle: front reaches the tip (z 0.031), inner face on y = 0, so paddles meet at Jaw 0.
            Part(hinge, PrimitiveType.Sphere, "Paddle", color,
                 new Vector3(0.0044f, 0.0012f, 0.0070f), new Vector3(0f, s * 0.0006f, 0.0275f), 0f);
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // Hinge pin across the jaws (axis along local X), steel, not tinted. Tip space: z = -JawLen.
            GameObject pin = MakePart(PrimitiveType.Cylinder, "HingePin", parent, PinColor);
            pin.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            pin.transform.localScale = new Vector3(0.0012f, 0.0022f, 0.0012f);
            pin.transform.localPosition = new Vector3(0f, 0f, -JawLen);
        }

        void Part(Transform hinge, PrimitiveType type, string partName, Color color,
                  Vector3 scale, Vector3 position, float pitchDeg)
        {
            GameObject go = MakeTipPart(type, partName, hinge, color);
            go.transform.localScale = scale;
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(pitchDeg, 0f, 0f);
        }
    }
}
