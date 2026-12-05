// ToothedGrasper: laparoscopic claw (toothed) grasping forceps, 5 mm class, ratchet handle.
//
// Real instrument: 5 mm claw grasper, 28 mm jaws on a 330 mm shaft (a 10 mm version has 45 mm jaws),
// interlocking teeth at the distal tip. It grips firmly and does not slip under traction, so it is
// used for heavy retraction and to pull the gallbladder out through a port. The same teeth tear serosa
// and perforate the gallbladder (bile and stone spillage).
// Modeling choices, not facts about every real claw (vendors differ, some are double action): single
// action (lower jaw fixed in line with the shaft, upper jaw swings 45 degrees, about 20 mm tip mouth)
// and 2 teeth on the moving jaw that fit between 3 on the fixed jaw.
//
// Where it may go: never on the intact cystic duct, cystic artery, common bile duct, bowel or liver
// during dissection. At extraction, after division, the gallbladder neck or the specimen-side cystic
// duct stump is the normal grip (SAGES Manual, quoted in Heard 2020).
//
// Tasks and steps:
//   - chole_cvs retract_gallbladder: grip a thick-walled fundus, or a distended one after decompression
//     (needle or aspirator), and push it cephalad. On a tense, undrained gallbladder the teeth puncture
//     the wall. Step code must not award step_complete:retract_gallbladder from HeldStructureId alone:
//     anatomy is static and the hold persists after the tip moves away, so it is no evidence of
//     retraction.
//   - chole_cvs, after divide_duct and divide_artery: extraction (grip the neck or the duct stump, pull
//     into the port). C's step list has no extraction step: unscored HeldStructureId state only.
//     Caveat: case_001's cystic_duct is one tube that is not split at division, so an extraction grip on
//     the stump touches cystic_duct and InstrumentBase writes critical_contact:cystic_duct, which would
//     read correct technique as a safety violation. The main session must run extraction after
//     task_end, or B and C must agree how the divided stump is handled. This class changes no event logic.
//   - Teaching case: the claw on the intact cystic_duct or common_bile_duct, before clip_duct or
//     divide_duct, sets HeldStructureId to that critical ID (critical_contact: see Events).
//   - Not for fls_peg_transfer or fls_pattern_cut: peg pick-up lives only in Grasper.cs.
//
// Tool ID: grasper_L or grasper_R through HandToolId (both on the contract list, not proposed). Set
// HandToolId after AddComponent and before Init. Register it IN PLACE OF Grasper for that hand, never
// both (duplicate pose lines). The current InstrumentRack keys equip and registration by ToolId, so
// hosting this class needs a rack change in the main session.
//
// Action input (LMB or Space, Toggle mode = the ratchet): press 1 closes the claw and it stays locked;
// press 2 releases it. The grip is decided at the closing press, from what lies inside the open mouth
// over the distal half of the jaw, then the upper jaw swings shut in about 125 ms. ActionHeld is ignored.
//
// Events: none written by this class (no LogEvent, no LogCut, no grasp event; the list is closed).
// critical_contact:<structure_id> is written by InstrumentBase once per entry of its contact probe on a
// critical structure, usually as the tip arrives, before any press. Closing the claw does not write one
// by itself; the refresh at the press writes one only if it is that probe's first entry on the
// structure. Opening the claw is not a drop.
// Pose lines: jaw from the base (1 open, 0 closed, normalized although only the upper jaw moves),
// contact from the base probe (critical first, then lowest ID), force always null.
// Traumatic, the hold and the tool's identity are not in telemetry: grasper_L/R cannot tell toothed
// from atraumatic. Showing that to C needs a contract change by the owner.
//
// Sources:
//   https://storage.mtender.gov.md/get/b7c8c604-18ee-458c-8363-5abbceb437fd-1728289036371
//     (hand-instrument catalog: 5 mm claw 28 mm jaws, 10 mm claw 45 mm jaws, ratchet, gallbladder retrieval)
//   https://pmc.ncbi.nlm.nih.gov/articles/PMC7217587 (Heard 2020: extraction holding the neck or cystic
//     duct region, quoting the SAGES Manual)
//   https://pmc.ncbi.nlm.nih.gov/articles/PMC4039679 (toothed grasper as a cause of gallbladder perforation)
//
// Training only, not for clinical use.

using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Toothed (claw) grasper, single action with a ratchet. Holding is state only, because anatomy is
    /// static rigid MeshColliders: HeldStructure means "jaws locked on X". It is chosen at the closing
    /// press from the bite region (inside the open mouth, distal half of the jaw) and kept until the jaws
    /// open, ResetTool runs, the tool is disabled or hidden (that also releases the ratchet), or the
    /// structure is destroyed. It is NOT cleared when the tool moves away, so it is no evidence of
    /// retraction; a follow or extraction feature is the main session's job. Writes no telemetry events.
    ///
    /// HeldStructure is critical first: a bite that also takes the cystic duct holds cystic_duct even when
    /// the teeth are mostly on Hartmann's pouch. A follow or extraction feature should move HeldTissue
    /// (the non-critical structure in the bite) and use HeldIncludesCritical for safety feedback.
    /// Contact (tint, pose lines) comes from a different region than the hold, so the two can differ.
    /// </summary>
    public class ToothedGrasper : HandedTwoJawInstrument
    {
        // Real 5 mm claw jaw, 28 mm.
        const float Length = 0.028f;
        // Closed envelope 3.7 mm wide x 2.8 mm tall, corners at 2.3 mm radius: inside a 5 mm trocar.
        // The rendered base shaft is 4 mm, so the jaw corners stand 0.3 mm proud of it.
        const float JawWidth = 0.0037f;
        const float JawThickness = 0.0010f;
        const float JawCenterY = 0.0009f;       // inner faces at y = +/-0.0004: 0.8 mm tooth gap when closed
        const float InnerFaceY = JawCenterY - JawThickness * 0.5f;
        // Teeth: 0.7 mm wide (above the ~0.7 mm VR aliasing floor), 0.8 mm tall, 1.0 mm deep, ending
        // 0.2 mm short of the jaw tip.
        const float ToothWidth = 0.0007f;
        const float ToothHeight = 0.0008f;
        const float ToothDepth = 0.0010f;
        const float ToothTipInset = 0.0007f;    // tooth centre 0.7 mm behind the jaw tip (z = 0.0273 at 28 mm)
        const float ToothCenterY = 0.0001f;     // embedded 0.1 mm in its jaw, tip 0.1 mm short of the other jaw
        // Clevis collar: covers the 2.3 mm jaw corners at the hinge, still under a 5 mm trocar.
        const float CollarDiameter = 0.0048f;
        const float CollarLength = 0.0024f;

        // Bite region for the hold, in the tool frame: a box over the distal half of the jaw (z from
        // -Length/2 to 0), x within the jaw width plus 0.5 mm, from the fixed lower jaw's mid-plane up
        // into the open mouth, at most 6 mm deep. Its top follows the upper jaw at the start of the
        // distal half, so a half-open claw takes a shallower bite.
        const float BiteHalfWidth = JawWidth * 0.5f + 0.0005f;
        const float BiteFloorY = -JawCenterY;
        const float BiteMaxTopY = 0.006f;

        // 2 upper teeth fall in the gaps between 3 lower teeth with 0.05 mm X clearance, so closed teeth
        // interdigitate without overlapping (no z-fighting). Outer lower teeth end at the jaw edge.
        static readonly float[] UpperToothX = { -0.00075f, 0.00075f };
        static readonly float[] LowerToothX = { -0.0015f, 0f, 0.0015f };
        static readonly Color ToothSteel = new Color(0.85f, 0.86f, 0.88f);
        static readonly Color CollarSteel = new Color(0.55f, 0.56f, 0.58f);

        readonly Collider[] _biteHits = new Collider[32];

        /// <summary>The teeth pierce serosa: perforation and spillage risk. Not reported in telemetry.</summary>
        public bool Traumatic = true;

        /// <summary>Structure the claw is locked on, critical first, or null. Chosen at the closing press.</summary>
        public AnatomyStructure HeldStructure { get; private set; }

        /// <summary>ID of HeldStructure, or null. The Unity-null check makes it null once the structure is destroyed.</summary>
        public string HeldStructureId { get { return HeldStructure != null ? HeldStructure.Id : null; } }

        /// <summary>Non-critical structure in the same bite (lowest ID), or null. What a follow feature should move.</summary>
        public AnatomyStructure HeldTissue { get; private set; }

        /// <summary>ID of HeldTissue, or null.</summary>
        public string HeldTissueId { get { return HeldTissue != null ? HeldTissue.Id : null; } }

        /// <summary>True when the bite includes a critical structure (HeldStructure is critical first).</summary>
        public bool HeldIncludesCritical { get { return HeldStructure != null && HeldStructure.Critical; } }

        public override string DisplayName { get { return "toothed grasper"; } }
        public override string ActionHelp { get { return "LMB or Space: close claw (locks) / open. Toothed: gallbladder only"; } }

        protected override float JawLength { get { return Length; } }
        // Per moving jaw. Single action: only the upper jaw opens, so the tip mouth is about 20 mm.
        protected override float JawOpenAngle { get { return 45f; } }
        // The lower jaw is fixed in line with the shaft and slid under the tissue; the upper jaw swings.
        protected override bool BothJawsMove { get { return false; } }
        // InputMode stays Toggle (ratchet: closes and locks, next press releases). JawSpeed stays 8.

        // Contact probe (tint, contact, critical_contact): z from -0.008 to 0 on the shaft axis, the tip
        // teeth and the distal jaw. Base-default radius; do not enlarge it, a fat sphere writes false
        // critical_contact lines next to the duct. The hold uses the bite region instead.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.004f); } }
        protected override float ProbeRadius { get { return 0.004f; } }

        // Awake runs inside AddComponent, before the caller sets HandToolId, so validate here.
        void Start()
        {
            if (HandToolId != Ids.GrasperL && HandToolId != Ids.GrasperR)
                Debug.LogError("[ToothedGrasper] HandToolId must be " + Ids.GrasperL + " or " + Ids.GrasperR
                               + ", got: " + (HandToolId ?? "null"));
        }

        // SetVisible(false) deactivates the GameObject, so LateUpdate and TickVariant stop. A hidden tool
        // holds nothing (the base also clears its contact): release the ratchet so Closed and the hold
        // agree. The jaw animates open when the tool is shown again.
        void OnDisable()
        {
            SetClosed(false);
            ClearHold();
        }

        /// <summary>
        /// Picks the hold from the bite region, not from the base probe list (between): that sphere sits
        /// on the shaft axis, so it reaches under the outside of the fixed lower jaw and misses the open
        /// mouth. Same deterministic rule as the base Contact: a critical structure first, then the lowest
        /// ordinal ID. Closing on nothing: jaws locked, nothing held. Runs once per press, not per frame.
        /// </summary>
        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            ClearHold();
            if (!isActiveAndEnabled) return;

            // The jaw has not moved yet: Jaw is the opening at the press. Upper jaw inner face at hinge
            // distance d, opening a: y = InnerFaceY cos a + d sin a; take d = Length / 2.
            float a = Mathf.Clamp01(Jaw) * JawOpenAngle * Mathf.Deg2Rad;
            float top = Mathf.Min(InnerFaceY * Mathf.Cos(a) + Length * 0.5f * Mathf.Sin(a), BiteMaxTopY);
            Vector3 centre = transform.TransformPoint(new Vector3(0f, (BiteFloorY + top) * 0.5f, -Length * 0.25f));
            Vector3 half = new Vector3(BiteHalfWidth, (top - BiteFloorY) * 0.5f, Length * 0.25f);
            int n = Physics.OverlapBoxNonAlloc(centre, half, _biteHits, transform.rotation, ~0,
                                               QueryTriggerInteraction.Ignore);

            AnatomyStructure best = null;
            AnatomyStructure tissue = null;
            for (int i = 0; i < n; i++)
            {
                Collider col = _biteHits[i];
                _biteHits[i] = null;
                if (col == null) continue;
                AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
                if (s == null || string.IsNullOrEmpty(s.Id)) continue;
                if (best == null
                    || (s.Critical && !best.Critical)
                    || (s.Critical == best.Critical && string.CompareOrdinal(s.Id, best.Id) < 0))
                    best = s;
                if (!s.Critical && (tissue == null || string.CompareOrdinal(s.Id, tissue.Id) < 0))
                    tissue = s;
            }
            HeldStructure = best;
            HeldTissue = tissue;
        }

        protected override void OnOpened()
        {
            ClearHold();
        }

        protected override void ResetVariant()
        {
            ClearHold();
        }

        // Does not read ActionHeld (Toggle mode would double-fire). Drops stale references to destroyed
        // structures (case reload) so the C# references match the IDs.
        protected override void TickVariant()
        {
            if (!ReferenceEquals(HeldStructure, null) && HeldStructure == null) HeldStructure = null;
            if (!ReferenceEquals(HeldTissue, null) && HeldTissue == null) HeldTissue = null;
        }

        void ClearHold()
        {
            HeldStructure = null;
            HeldTissue = null;
        }

        /// <summary>
        /// Jaw body plus teeth, all parented to the hinge (never to the scaled jaw cube, or they inherit
        /// its non-uniform scale). Hinge frame: z = 0 at the hinge, z = Length at the tip.
        /// </summary>
        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            float side = upper ? 1f : -1f;

            GameObject body = MakeTipPart(PrimitiveType.Cube, upper ? "JawUpper" : "JawLower", hinge, color);
            body.transform.localScale = new Vector3(JawWidth, JawThickness, Length);
            body.transform.localPosition = new Vector3(0f, side * JawCenterY, Length * 0.5f);

            // Steel, not tinted, so the teeth read against the tinted jaws. Shadows off: the default
            // shadow bias is far larger than a sub-millimetre tooth (acne or detached shadows).
            float[] xs = upper ? UpperToothX : LowerToothX;
            string prefix = upper ? "ToothUpper" : "ToothLower";
            Vector3 size = new Vector3(ToothWidth, ToothHeight, ToothDepth);
            for (int i = 0; i < xs.Length; i++)
            {
                GameObject tooth = MakePart(PrimitiveType.Cube, prefix + i, hinge, ToothSteel);
                tooth.transform.localScale = size;
                tooth.transform.localPosition = new Vector3(xs[i], side * ToothCenterY, Length - ToothTipInset);
                Renderer r = tooth.GetComponent<Renderer>();
                if (r != null) r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        /// <summary>Clevis collar over the hinge pivots. Cylinder axis is Y and height 2, so rotate and halve.</summary>
        protected override void BuildExtras(Transform parent, Color color)
        {
            GameObject collar = MakePart(PrimitiveType.Cylinder, "Clevis", parent, CollarSteel);
            collar.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            collar.transform.localScale = new Vector3(CollarDiameter, CollarLength * 0.5f, CollarDiameter);
            collar.transform.localPosition = new Vector3(0f, 0f, -Length + CollarLength * 0.5f);
        }
    }
}
