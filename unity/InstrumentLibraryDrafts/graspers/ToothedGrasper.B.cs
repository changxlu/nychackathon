using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Toothed (claw) grasper: emulates a 5 mm laparoscopic claw grasping forceps with 2x3
    /// interlocking teeth at the distal tip (2 teeth on the moving jaw fit between 3 on the fixed
    /// jaw), single action (the lower jaw is fixed in line with the shaft, the upper jaw swings),
    /// ratchet handle. Real jaws are about 28 mm; the sim uses 21 mm (28/16 of the library's 12 mm
    /// atraumatic jaw). Traumatic: the teeth go through the serosa, so it grips firmly but can
    /// perforate the gallbladder. Never meant for the cystic duct, cystic artery, common bile duct,
    /// bowel or liver.
    ///
    /// Tasks: chole_cvs retract_gallbladder (fundus retraction on a thick or distended gallbladder),
    /// and gallbladder extraction after divide_duct / divide_artery (grip the neck, pull into the
    /// port; unscored, C has no extraction step). Not for fls_peg_transfer or fls_pattern_cut: it
    /// cannot hold pegs (peg logic lives only in Grasper).
    ///
    /// Tool ID: grasper_L or grasper_R through HandToolId (existing contract IDs, not proposed).
    /// Set HandToolId after AddComponent and before Init. It replaces the atraumatic Grasper on that
    /// hand: never register both under the same ID (duplicate pose lines).
    ///
    /// Action input (left mouse or Space), Toggle like the ratchet handle: press 1 closes the claw
    /// and locks it, press 2 opens it. The grip is decided at the press, from the structures under
    /// the probe at that moment.
    ///
    /// Events: none written here. No cut, no clip_placed, no drop, no grasp event. critical_contact
    /// comes from InstrumentBase once per contact entry with a critical structure (also when the claw
    /// closes on one). Grasping shows in telemetry through jaw and contact only.
    ///
    /// HeldStructure means "jaws locked on X": set when the jaws close, cleared when they open, on
    /// reset, when the tool is disabled or hidden, and reads null if the structure is destroyed. It
    /// is not cleared when the tip moves away (anatomy is static); a follow or extraction feature is
    /// the main session's job. Traumatic and HeldStructureId are not in telemetry, and C cannot tell
    /// this from the atraumatic grasper by tool ID; changing that needs a contract change by the owner.
    ///
    /// Sources:
    ///   https://pmc.ncbi.nlm.nih.gov/articles/PMC7217587 (Heard et al. 2020, extraction with a grasper on the neck)
    ///   https://pmc.ncbi.nlm.nih.gov/articles/PMC4039679 (spilt gallstones: toothed grasper as a perforation cause)
    ///   https://storage.mtender.gov.md/get/b7c8c604-18ee-458c-8363-5abbceb437fd-1728289036371 (hand-instrument catalog: 5 mm claw, 28 mm jaws)
    ///
    /// Training only, not for clinical use.
    /// </summary>
    public class ToothedGrasper : HandedTwoJawInstrument
    {
        const float JawWidth = 0.0030f;
        const float JawThickness = 0.0010f;
        const float JawOffsetY = 0.0009f;   // inner faces at +/-0.0004: 0.8 mm tooth gap when closed
        const float ToothWidth = 0.0005f;
        const float ToothHeight = 0.0008f;
        const float ToothDepth = 0.0008f;
        const float ToothCenterY = 0.0001f; // embedded 0.1 mm in its jaw, 0.1 mm short of the other
        const float CollarDiameter = 0.0036f;
        const float CollarLength = 0.0024f;

        static readonly Color ToothColor = new Color(0.85f, 0.86f, 0.88f);
        static readonly Color CollarColor = new Color(0.55f, 0.56f, 0.58f);
        // 2 teeth on the moving jaw interdigitate with 3 on the fixed jaw, 0.05 mm side gaps.
        static readonly float[] UpperToothX = { -0.00055f, 0.00055f };
        static readonly float[] LowerToothX = { -0.0011f, 0f, 0.0011f };

        /// <summary>The teeth pierce tissue. Informational; not in telemetry.</summary>
        public bool Traumatic = true;

        /// <summary>Structure the jaws locked on at the last closing, or null. See the class comment.</summary>
        public AnatomyStructure HeldStructure { get; private set; }

        /// <summary>ID of HeldStructure; null when nothing is held or the structure was destroyed.</summary>
        public string HeldStructureId { get { return HeldStructure != null ? HeldStructure.Id : null; } }

        public override string DisplayName { get { return "toothed grasper"; } }
        public override string ActionHelp { get { return "LMB or Space: close claw (locks) / open"; } }

        protected override float JawLength { get { return 0.021f; } }
        protected override float JawOpenAngle { get { return 45f; } }   // upper jaw only
        protected override bool BothJawsMove { get { return false; } }  // single action

        // Distal half of the jaw where the teeth bite, on the shaft axis next to the fixed jaw.
        // Kept small on purpose: a larger sphere gives false critical_contact lines near the duct.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.0045f); } }
        protected override float ProbeRadius { get { return 0.005f; } }

        void Start()
        {
            // Not in Awake: Awake runs inside AddComponent, before the caller sets HandToolId.
            if (HandToolId != Ids.GrasperL && HandToolId != Ids.GrasperR)
                Debug.LogError("[ToothedGrasper] HandToolId must be " + Ids.GrasperL + " or " + Ids.GrasperR + ", got: " + HandToolId);
        }

        // SetVisible(false) deactivates the GameObject; a hidden tool holds nothing.
        void OnDisable() { HeldStructure = null; }

        // Parts hang off the hinge (z = 0 at the hinge, z = JawLength at the tip), never off the
        // scaled jaw cube, so they do not inherit its non-uniform scale.
        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            float side = upper ? 1f : -1f;
            GameObject jaw = MakeTipPart(PrimitiveType.Cube, upper ? "JawUpper" : "JawLower", hinge, color);
            jaw.transform.localScale = new Vector3(JawWidth, JawThickness, JawLength);
            jaw.transform.localPosition = new Vector3(0f, side * JawOffsetY, JawLength * 0.5f);

            float[] xs = upper ? UpperToothX : LowerToothX;
            float z = JawLength - ToothDepth * 0.75f; // 0.0204 for a 21 mm jaw
            for (int i = 0; i < xs.Length; i++)
            {
                GameObject tooth = MakePart(PrimitiveType.Cube, (upper ? "ToothUpper" : "ToothLower") + i, hinge, ToothColor);
                tooth.transform.localScale = new Vector3(ToothWidth, ToothHeight, ToothDepth);
                tooth.transform.localPosition = new Vector3(xs[i], side * ToothCenterY, z);
                // Default shadow bias is far larger than a 0.5 mm tooth: no shadow, no acne.
                tooth.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // Clevis collar over the hinge pivots. Cylinder: axis Y, height 2, so rotate onto +Z and
        // scale.y is half the length.
        protected override void BuildExtras(Transform parent, Color color)
        {
            GameObject collar = MakePart(PrimitiveType.Cylinder, "Clevis", parent, CollarColor);
            collar.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            collar.transform.localScale = new Vector3(CollarDiameter, CollarLength * 0.5f, CollarDiameter);
            collar.transform.localPosition = new Vector3(0f, 0f, -JawLength + CollarLength * 0.5f);
        }

        // Same rule as InstrumentBase.Contact: critical first, then the lowest ordinal ID, so a claw
        // closed across the gallbladder and the cystic duct reports cystic_duct. The base already
        // refreshed contacts before this call. Closing on nothing leaves HeldStructure null.
        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            AnatomyStructure best = null;
            for (int i = 0; i < between.Count; i++)
            {
                AnatomyStructure s = between[i];
                if (s == null || string.IsNullOrEmpty(s.Id)) continue;
                if (best == null
                    || (s.Critical && !best.Critical)
                    || (s.Critical == best.Critical && string.CompareOrdinal(s.Id, best.Id) < 0))
                    best = s;
            }
            HeldStructure = best;
        }

        protected override void OnOpened() { HeldStructure = null; }

        protected override void ResetVariant() { HeldStructure = null; }
    }
}
