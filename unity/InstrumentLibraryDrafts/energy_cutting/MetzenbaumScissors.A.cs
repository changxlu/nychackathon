// MetzenbaumScissors: curved laparoscopic Metzenbaum-type scissors, the default cold scissors.
//
// Real instrument: 5 mm insulated shaft, 33 cm working length, curved blunt-tipped blades about
// 15 to 18 mm long ("mini" 10 to 12 mm). Double action: both blades pivot on one pin, driven by a
// push rod and links. Non-locking ring handle: squeezing closes both blades, releasing reopens
// them. The curve lies in the opening plane and keeps the tips in view on the monitor. The
// monopolar post is out of scope here (the hook covers energy); these are cold scissors.
// Modelled: 15 mm blades of three segments bent 0/10/22 degrees (about 2.8 mm tip deflection
// toward +Y), 20 degrees per blade at full opening (about 10 mm tip gap), 0.125 s full travel.
//
// Tasks and steps: chole_cvs, right hand, Divide stage: cuts cystic_artery and cystic_duct between
// clips after critical_view. Its cut lines feed the task layer's divide_artery and divide_duct
// steps (decided there from cut plus clip state, never here). fls_pattern_cut: cutting the marked
// circle, but contracts/ids.json has no gauze or pattern structure ID yet, so no cut line can be
// written in that task until one is added.
//
// Tool ID: scissors (Ids.Scissors), an existing ID on the AGENTS.md 2.3 list, not proposed.
// Drop-in variant of Runtime/Instruments/Scissors.cs: REPLACE that InstrumentRack registry entry,
// never register both (same tool ID; TelemetryHub keeps one tool per ID).
//
// Action input: Hold (matches the non-locking handle). Desktop: hold LMB or Space = blades closed,
// release = open. VR: trigger -> ActionHeld, with hysteresis in the VR input layer (on >= 0.6,
// off <= 0.4) so a hovering trigger does not chatter and write repeated cuts. Press() does nothing
// in Hold mode. Set ToggleInput = true for parity with Runtime Scissors (each press flips the
// blades); the cut rule and the arm guard are the same in both modes.
// Arm guard: input already held when the tool appears (swap, SetVisible, ResetTool) closes the
// blades but cuts nothing; one frame with the input up re-arms.
//
// Events written: cut:<structure_id> only, through InstrumentBase.LogCut (nothing unless a task is
// running and the event is valid), tool "scissors". One line per structure between the blades at
// each armed open-to-closed change, in ordinal ID order, written at the close command (not when
// the blades meet 0.125 s later). Holding closed adds nothing; each new squeeze can cut again,
// including the same tube (no debounce, same rule as Scissors.cs). Any structure counts, liver
// and gallbladder included; the scorer judges wrong-structure cuts. critical_contact:<id> comes
// from InstrumentBase, never from here, and precedes a cut line on the same critical tube.
//
// Sources:
//   https://accessgudid.nlm.nih.gov/devices/00887482149539  (curved, non-locking, 5 mm, 330 mm)
//   https://patents.google.com/patent/EP1066798A2  (common pivot, rod and link drive, curve for tip visibility)
//   https://ales.amegroups.org/article/view/5766/html  (clip, then divide with scissors after the CVS pause)
// Unsourced estimates: 20 degree opening, blade plate 0.7 mm, blade height 1.8 to 1.1 mm, clevis size.
//
// Training only, not for clinical use.

using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Curved double-action cold scissors in the "scissors" slot. Jaw 1 = open, 0 = closed.
    /// Closing writes cut:&lt;id&gt; once for every structure between the blades at that moment.
    /// Pose origin stays on the shaft axis at the chord end of the blades; the probe follows the curve.
    /// </summary>
    public class MetzenbaumScissors : TwoJawInstrument
    {
        // ---- real-instrument dimensions, meters ----
        const float BladeLength = 0.015f;          // hinge to chord end; standard curved blade 15 to 18 mm
        const float OpenAngle = 20f;               // per blade at Jaw = 1 (estimate, no source)
        const float BladeThickness = 0.0007f;      // plate thickness along X (the pin axis)
        const float BladeOffsetX = 0.00036f;       // blades 0.02 mm apart, faces never coplanar
        const float SeamOverlap = 1.04f;           // segments 4% longer to hide seams at the bends
        static readonly float[] BendDeg = { 0f, 10f, 22f };                 // cumulative bend toward +Y
        static readonly float[] BladeHeight = { 0.0018f, 0.0015f, 0.0011f }; // base to tip, along Y
        static readonly Vector3 TipScale = new Vector3(0.0007f, 0.0011f, 0.0011f); // blunt Metzenbaum tip

        const float ClevisDiameter = 0.0045f;      // hides the 4 mm primitive / 5 mm real shaft step
        const float ClevisBehindHinge = 0.004f;    // clevis body behind the pivot
        const float ClevisPastHinge = 0.0012f;     // fork wraps the pivot; blades leave through its slot
        const float PinDiameter = 0.0012f;
        const float PinLength = 0.0048f;           // along X; ends just proud of the clevis (screw heads)
        const float SleeveDiameter = 0.0046f;      // black insulation cue on the shaft, no energy behaviour
        const float SleeveLength = 0.030f;

        static readonly Color ClevisColor = new Color(0.12f, 0.12f, 0.12f);
        static readonly Color PinColor = new Color(0.80f, 0.80f, 0.82f);
        static readonly Color SleeveColor = new Color(0.03f, 0.03f, 0.03f);

        // Probe at the mid-distal blade, where surgeons cut: 9 mm from the pivot, raised 0.7 mm to
        // the blade centre line on the curve. Radius about the open blade gap there (9 mm x sin 20).
        // Must stay above 0.003 (common_bile_duct tube radius): MeshColliders are surfaces, so a
        // smaller sphere centred inside the duct would touch nothing and a wrong cut would go unrecorded.
        static readonly Vector3 CutProbeCenter = new Vector3(0f, 0.0007f, -0.006f);
        const float CutProbeRadius = 0.0032f;

        /// <summary>
        /// False (default): Hold, like the non-locking handle. True: Toggle, parity with Runtime
        /// Scissors. Change it before Init or while the blades are open.
        /// </summary>
        public bool ToggleInput;

        public override string ToolId { get { return Ids.Scissors; } }
        public override string DisplayName { get { return "Metzenbaum scissors (curved)"; } }
        public override string ActionHelp
        {
            get
            {
                return ToggleInput
                    ? "LMB or Space: close/open blades"
                    : "Hold LMB or Space: close blades (cuts what is between); release: open";
            }
        }

        protected override float JawLength { get { return BladeLength; } }   // TipLength follows
        protected override float JawOpenAngle { get { return OpenAngle; } }
        protected override float JawSpeed { get { return 8f; } }             // 0.125 s per full travel
        protected override JawInput InputMode { get { return ToggleInput ? JawInput.Toggle : JawInput.Hold; } }
        protected override bool BothJawsMove { get { return true; } }        // double action
        protected override Vector3 ProbeCenter { get { return CutProbeCenter; } }
        protected override float ProbeRadius { get { return CutProbeRadius; } }

        /// <summary>
        /// Cut lines actually written on the most recent closing. 0 when no task runs, nothing was
        /// between the blades, or the closing was not armed. Not cleared on opening.
        /// </summary>
        public int LastCutCount { get; private set; }

        /// <summary>True when the next closing may cut (the input has been seen up since the tool appeared).</summary>
        public bool Armed { get { return _armed; } }

        // A freshly built tool starts armed. InstrumentRack hides every tool right after Init
        // (OnDisable disarms), so in the rack each show needs one frame with the input up first.
        bool _armed = true;
        readonly List<AnatomyStructure> _cut = new List<AnatomyStructure>(8);

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            string side = upper ? "BladeUpper" : "BladeLower";

            // Segment length so the chord of the curved blade ends exactly at z = 0 (the pose origin).
            float cosSum = 0f;
            for (int i = 0; i < BendDeg.Length; i++) cosSum += Mathf.Cos(BendDeg[i] * Mathf.Deg2Rad);
            float s = JawLength / cosSum;

            Vector3 p = new Vector3(upper ? BladeOffsetX : -BladeOffsetX, 0f, 0f);
            for (int i = 0; i < BendDeg.Length; i++)
            {
                float th = BendDeg[i] * Mathf.Deg2Rad;
                Vector3 d = new Vector3(0f, Mathf.Sin(th), Mathf.Cos(th));
                GameObject seg = MakeTipPart(PrimitiveType.Cube, side + i, hinge, color);
                seg.transform.localPosition = p + d * (s * 0.5f);
                seg.transform.localRotation = Quaternion.Euler(-BendDeg[i], 0f, 0f); // tilts +Z toward +Y
                seg.transform.localScale = new Vector3(BladeThickness, BladeHeight[i], s * SeamOverlap);
                p += d * s;
            }

            GameObject tip = MakeTipPart(PrimitiveType.Sphere, side + "Tip", hinge, color);
            tip.transform.localPosition = p;
            tip.transform.localScale = TipScale;
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // Clevis: cylinder axis along Z (Cylinder is 2 m tall, so y-scale = half the length).
            float clevisLen = ClevisBehindHinge + ClevisPastHinge;
            GameObject clevis = MakePart(PrimitiveType.Cylinder, "Clevis", parent, ClevisColor);
            clevis.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            clevis.transform.localScale = new Vector3(ClevisDiameter, clevisLen * 0.5f, ClevisDiameter);
            clevis.transform.localPosition = new Vector3(0f, 0f, -JawLength - ClevisBehindHinge + clevisLen * 0.5f);

            // Pivot pin: axis along X, through both hinges.
            GameObject pin = MakePart(PrimitiveType.Cylinder, "PivotPin", parent, PinColor);
            pin.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            pin.transform.localScale = new Vector3(PinDiameter, PinLength * 0.5f, PinDiameter);
            pin.transform.localPosition = new Vector3(0f, 0f, -JawLength);

            // Insulation sleeve behind the clevis: monopolar-shaft look only.
            GameObject sleeve = MakePart(PrimitiveType.Cylinder, "InsulationSleeve", parent, SleeveColor);
            sleeve.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            sleeve.transform.localScale = new Vector3(SleeveDiameter, SleeveLength * 0.5f, SleeveDiameter);
            sleeve.transform.localPosition = new Vector3(0f, 0f, -JawLength - ClevisBehindHinge - SleeveLength * 0.5f);
        }

        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            LastCutCount = 0;
            if (!_armed) return; // input carried over from a swap, reset or show: not a learner closing

            // Copy: the base clears and reuses its list. Then a stable, PhysX-independent line order.
            _cut.Clear();
            if (between != null)
                for (int i = 0; i < between.Count; i++)
                    if (between[i] != null) _cut.Add(between[i]);
            SortById(_cut);

            for (int i = 0; i < _cut.Count; i++)
                if (LogCut(_cut[i])) LastCutCount++;
            _cut.Clear();
        }

        protected override void TickVariant()
        {
            if (!ActionHeld) _armed = true;
        }

        protected override void ResetVariant()
        {
            LastCutCount = 0;
            _armed = false;
        }

        // SetVisible(false) deactivates the GameObject; a held input on re-show must not cut.
        void OnDisable()
        {
            _armed = false;
        }

        // Insertion sort by ordinal ID: no allocation, a handful of items at most.
        static void SortById(List<AnatomyStructure> list)
        {
            for (int i = 1; i < list.Count; i++)
            {
                AnatomyStructure key = list[i];
                int j = i - 1;
                while (j >= 0 && string.CompareOrdinal(list[j].Id, key.Id) > 0)
                {
                    list[j + 1] = list[j];
                    j--;
                }
                list[j + 1] = key;
            }
        }
    }
}
