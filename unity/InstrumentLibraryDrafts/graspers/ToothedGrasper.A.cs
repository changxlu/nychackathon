// ToothedGrasper: laparoscopic claw (toothed) grasping forceps, 5 mm class, single action, ratchet
// handle, 2x3 interlocking teeth at the distal tip (2 teeth on the moving upper jaw fit between 3 on
// the fixed lower jaw). Real jaws are 28 mm long on a 330 mm shaft; a 10 mm version has 45 mm jaws.
// It grips firmly and does not slip under traction, which is why it is used for heavy retraction and
// to pull the gallbladder out through a port, and also why it tears serosa and perforates the
// gallbladder (bile and stone spillage). Never used on the cystic duct, cystic artery, common bile
// duct, bowel or liver.
//
// Tasks and steps:
//   - chole_cvs retract_gallbladder: grip a thick or distended fundus and push it cephalad.
//   - chole_cvs, after divide_duct and divide_artery: extraction (grip the neck, pull into the port).
//     C's step list has no extraction step, so this is unscored HeldStructureId state only.
//   - Teaching case: closing the claw on cystic_duct or common_bile_duct gives critical_contact from
//     InstrumentBase and HeldStructureId set to that critical ID.
//   - Not for fls_peg_transfer or fls_pattern_cut: peg pick-up lives only in Grasper.cs.
//
// Tool ID: grasper_L or grasper_R through HandToolId (both on the contract list, not proposed). Set
// HandToolId after AddComponent and before Init. It replaces the atraumatic Grasper on that hand:
// never register both under the same ID (duplicate pose lines).
//
// Action input (LMB or Space, Toggle mode = the ratchet handle): press 1 closes the claw and it stays
// locked; press 2 releases it. The grip is decided at the press, from the structures under the
// distal teeth at that moment, then the upper jaw swings shut in about 125 ms. ActionHeld is ignored.
//
// Events: none written by this class (no LogEvent, no LogCut, no grasp event; the list is closed).
// critical_contact:<structure_id> is written by InstrumentBase once per contact entry with a critical
// structure, including when the claw closes on one. Opening the claw is not a drop.
// Pose lines: jaw from the base (1 open, 0 closed, normalized although only the upper jaw moves),
// contact from the base probe (critical first, then lowest ID), force always null.
// Traumatic and HeldStructureId are not in telemetry, and grasper_L/R cannot tell toothed from
// atraumatic. Showing that to C needs a contract change by the owner.
//
// Sources:
//   https://storage.mtender.gov.md/get/b7c8c604-18ee-458c-8363-5abbceb437fd-1728289036371
//     (hand-instrument catalog: 5 mm claw 28 mm jaws, 10 mm claw 45 mm jaws, ratchet, gallbladder retrieval)
//   https://pmc.ncbi.nlm.nih.gov/articles/PMC7217587 (gallbladder extraction through the umbilical port)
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
    /// static rigid MeshColliders: HeldStructure means "jaws locked on X". It is chosen when the jaws
    /// close and kept until they open, ResetTool runs, the tool is disabled or hidden, or the structure
    /// is destroyed. It is NOT cleared when the tool moves away; a follow or extraction feature is the
    /// main session's job. Writes no telemetry events.
    /// </summary>
    public class ToothedGrasper : HandedTwoJawInstrument
    {
        // Sim scale: the library default jaw (12 mm) stands for the real 16 mm atraumatic jaw, so the
        // real 28 mm claw jaw becomes 12 x 28 / 16 = 21 mm. Use 0.028 for true scale.
        const float Length = 0.021f;
        // Closed envelope 3.0 mm wide x 2.8 mm tall: inside the 4 mm base shaft and a 5 mm trocar.
        const float JawWidth = 0.0030f;
        const float JawThickness = 0.0010f;
        const float JawCenterY = 0.0009f;       // inner faces at y = +/-0.0004: 0.8 mm tooth gap when closed
        // Teeth: 0.5 mm wide, 0.8 mm tall, 0.8 mm deep, ending 0.2 mm short of the jaw tip.
        const float ToothWidth = 0.0005f;
        const float ToothHeight = 0.0008f;
        const float ToothDepth = 0.0008f;
        const float ToothTipInset = 0.0006f;    // tooth centre 0.6 mm behind the jaw tip (z = 0.0204 at 21 mm)
        const float ToothCenterY = 0.0001f;     // embedded 0.1 mm in its jaw, tip 0.1 mm short of the other jaw
        const float CollarDiameter = 0.0036f;
        const float CollarLength = 0.0024f;

        // 2 upper teeth fall in the gaps between 3 lower teeth with 0.05 mm X clearance, so closed
        // teeth interdigitate without overlapping (no z-fighting).
        static readonly float[] UpperToothX = { -0.00055f, 0.00055f };
        static readonly float[] LowerToothX = { -0.0011f, 0f, 0.0011f };
        static readonly Color ToothSteel = new Color(0.85f, 0.86f, 0.88f);
        static readonly Color CollarSteel = new Color(0.55f, 0.56f, 0.58f);

        /// <summary>The teeth pierce serosa: perforation and spillage risk. Not reported in telemetry.</summary>
        public bool Traumatic = true;

        /// <summary>Structure the claw is locked on, or null. Chosen at the closing press.</summary>
        public AnatomyStructure HeldStructure { get; private set; }

        /// <summary>ID of HeldStructure, or null. The Unity-null check makes it null once the structure is destroyed.</summary>
        public string HeldStructureId { get { return HeldStructure != null ? HeldStructure.Id : null; } }

        public override string DisplayName { get { return "toothed grasper"; } }
        public override string ActionHelp { get { return "LMB or Space: close claw (locks) / open"; } }

        protected override float JawLength { get { return Length; } }
        // Per moving jaw. Single action: only the upper jaw opens, so the tip mouth is about 16 mm.
        protected override float JawOpenAngle { get { return 45f; } }
        // The lower jaw is fixed in line with the shaft and slid under the tissue; the upper jaw swings.
        protected override bool BothJawsMove { get { return false; } }
        // InputMode stays Toggle (ratchet: closes and locks, next press releases). JawSpeed stays 8.

        // Distal half of the jaw, where the teeth bite: z from -0.0095 to +0.0005, on the shaft axis next
        // to the fixed lower jaw. Tissue deep near the hinge is not truly held. Do not enlarge it to the
        // whole jaw or the open mouth: a fat sphere writes false critical_contact lines next to the duct.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.0045f); } }
        protected override float ProbeRadius { get { return 0.005f; } }

        // Awake runs inside AddComponent, before the caller sets HandToolId, so validate here.
        void Start()
        {
            if (HandToolId != Ids.GrasperL && HandToolId != Ids.GrasperR)
                Debug.LogError("[ToothedGrasper] HandToolId must be " + Ids.GrasperL + " or " + Ids.GrasperR
                               + ", got: " + (HandToolId ?? "null"));
        }

        // SetVisible(false) deactivates the GameObject, so LateUpdate and TickVariant stop; clear here.
        // Closed may stay true; the next press opens.
        void OnDisable()
        {
            HeldStructure = null;
        }

        /// <summary>
        /// Same deterministic rule as the base Contact: a critical structure first, then the lowest
        /// ordinal ID, null if nothing is between the jaws. A claw closed across the gallbladder and the
        /// cystic duct holds cystic_duct, which is the conservative answer for safety teaching.
        /// The base has already called RefreshNow; the list is not kept.
        /// </summary>
        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            AnatomyStructure best = null;
            if (between != null && isActiveAndEnabled)
            {
                for (int i = 0; i < between.Count; i++)
                {
                    AnatomyStructure s = between[i];
                    if (s == null || string.IsNullOrEmpty(s.Id)) continue;
                    if (best == null
                        || (s.Critical && !best.Critical)
                        || (s.Critical == best.Critical && string.CompareOrdinal(s.Id, best.Id) < 0))
                        best = s;
                }
            }
            HeldStructure = best; // closing on nothing: jaws locked, nothing held
        }

        protected override void OnOpened()
        {
            HeldStructure = null;
        }

        protected override void ResetVariant()
        {
            HeldStructure = null;
        }

        // Does not read ActionHeld (Toggle mode would double-fire). Drops the stale reference to a
        // destroyed structure (case reload) so the C# reference matches HeldStructureId.
        protected override void TickVariant()
        {
            if (!ReferenceEquals(HeldStructure, null) && HeldStructure == null) HeldStructure = null;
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
            // shadow bias is far larger than a 0.5 mm tooth (acne or detached shadows).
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
