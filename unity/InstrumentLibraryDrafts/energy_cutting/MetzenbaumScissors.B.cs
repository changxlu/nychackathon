// MetzenbaumScissors: curved laparoscopic Metzenbaum-type scissors.
//
// Real instrument: the default cold scissors of most laparoscopic trays. 5 mm insulated shaft,
// 33 cm working length, curved blunt-tipped blades about 15 mm long, double action (both blades
// pivot on one pin), non-locking ring handle: squeeze closes, release opens.
//
// Tasks and steps:
// - chole_cvs, Divide stage: right hand divides cystic_artery and cystic_duct between clips. Its
//   cut:<id> lines feed the task layer's divide_artery and divide_duct steps; this class never
//   writes step_complete.
// - fls_pattern_cut: cutting the marked circle (no gauze structure ID exists yet in
//   contracts/ids.json, so no cut line can occur in that task until one is added).
//
// Tool ID: "scissors" (Ids.Scissors), on the contract list, not proposed. Drop-in variant for the
// existing scissors slot: register it in place of Runtime Scissors, never next to it.
//
// Action input (Hold): hold LMB or Space (VR: trigger, with hysteresis in the VR input layer) to
// close both blades; release to open. Input already held when the tool is swapped in, reset or
// re-shown does not cut until it is released and pressed again (arm guard).
//
// Events: cut:<structure_id> only, through LogCut (written only while a task runs), tool
// "scissors". One line per structure in the probe at each armed open-to-closed change, in ordinal
// ID order, at the close command. Holding closed writes nothing more; opening writes nothing.
// critical_contact:<id> comes from InstrumentBase. Pose: jaw 1 -> 0 in 0.125 s, force null.
//
// Sources:
// - https://accessgudid.nlm.nih.gov/devices/00887482149539 (curved, non-locking, 5 mm, 330 mm)
// - https://patents.google.com/patent/EP1066798A2 (curved double-action scissor, common pivot)
// - https://ales.amegroups.org/article/view/5766/html (lap chole: divide between clips after CVS)
//
// Training only, not for clinical use.

using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    public class MetzenbaumScissors : TwoJawInstrument
    {
        // Blade build: three straight segments per blade with cumulative bend toward +Y.
        static readonly float[] SegmentBendDeg = { 0f, 10f, 22f };
        static readonly float[] SegmentHeight = { 0.0018f, 0.0015f, 0.0011f };
        const float BladeThickness = 0.0007f;
        const float BladeXOffset = 0.00036f;   // 0.02 mm gap between closed blade faces, no z-fighting
        const float SeamOverlap = 1.04f;       // segments overlap 4% to hide seams
        static readonly Vector3 TipScale = new Vector3(0.0007f, 0.0011f, 0.0011f);

        static readonly Color ClevisColor = new Color(0.12f, 0.12f, 0.12f);
        static readonly Color PinColor = new Color(0.8f, 0.8f, 0.82f);

        public override string ToolId { get { return Ids.Scissors; } }
        public override string DisplayName { get { return "Metzenbaum scissors (curved)"; } }
        public override string ActionHelp { get { return "Hold LMB or Space: close blades (cuts what is between); release: open"; } }

        protected override float JawLength { get { return 0.015f; } }
        protected override float JawOpenAngle { get { return 20f; } }
        protected override JawInput InputMode { get { return JawInput.Hold; } }
        // JawSpeed (8 per s, 0.125 s per travel) and BothJawsMove (true) keep the base defaults.

        // Mid-distal blade, raised 0.7 mm to follow the curve. Radius stays above the 3 mm
        // common_bile_duct tube radius (MeshColliders are surfaces) and under the 4 mm default.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0.0007f, -0.006f); } }
        protected override float ProbeRadius { get { return 0.0032f; } }

        /// <summary>Cut lines actually written on the most recent closing (0 if none, unarmed, or no task). Not cleared on opening.</summary>
        public int LastCutCount { get; private set; }

        bool _armed;
        readonly List<AnatomyStructure> _cut = new List<AnatomyStructure>(8);

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            float cosSum = 0f;
            for (int i = 0; i < SegmentBendDeg.Length; i++) cosSum += Mathf.Cos(SegmentBendDeg[i] * Mathf.Deg2Rad);
            float s = JawLength / cosSum;   // chord ends exactly at the tip (local z = 0)

            Vector3 p = new Vector3(upper ? BladeXOffset : -BladeXOffset, 0f, 0f);
            string prefix = upper ? "BladeUpper" : "BladeLower";
            for (int i = 0; i < SegmentBendDeg.Length; i++)
            {
                float theta = SegmentBendDeg[i];
                float rad = theta * Mathf.Deg2Rad;
                Vector3 d = new Vector3(0f, Mathf.Sin(rad), Mathf.Cos(rad));
                GameObject seg = MakeTipPart(PrimitiveType.Cube, prefix + i, hinge, color);
                seg.transform.localPosition = p + d * (s * 0.5f);
                seg.transform.localRotation = Quaternion.Euler(-theta, 0f, 0f); // tilts +Z toward +Y
                seg.transform.localScale = new Vector3(BladeThickness, SegmentHeight[i], s * SeamOverlap);
                p += d * s;
            }

            GameObject tip = MakeTipPart(PrimitiveType.Sphere, prefix + "Tip", hinge, color);
            tip.transform.localPosition = p;
            tip.transform.localScale = TipScale;
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            GameObject clevis = MakePart(PrimitiveType.Cylinder, "Clevis", parent, ClevisColor);
            clevis.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // axis along Z
            clevis.transform.localScale = new Vector3(0.0045f, 0.002f, 0.0045f); // 4 mm long
            clevis.transform.localPosition = new Vector3(0f, 0f, -JawLength - 0.002f);

            GameObject pin = MakePart(PrimitiveType.Cylinder, "PivotPin", parent, PinColor);
            pin.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);      // axis along X
            pin.transform.localScale = new Vector3(0.0012f, 0.0024f, 0.0012f); // 4.8 mm long
            pin.transform.localPosition = new Vector3(0f, 0f, -JawLength);
        }

        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            LastCutCount = 0;
            if (!_armed) return; // input carried over from a swap, reset or show: not a learner closing

            // Copy: the base clears and reuses its list. Insertion sort by ordinal ID gives a stable
            // line order without allocating.
            _cut.Clear();
            for (int i = 0; i < between.Count; i++)
            {
                AnatomyStructure s = between[i];
                if (s == null) continue;
                int j = _cut.Count;
                _cut.Add(s);
                while (j > 0 && string.CompareOrdinal(_cut[j - 1].Id, s.Id) > 0)
                {
                    _cut[j] = _cut[j - 1];
                    j--;
                }
                _cut[j] = s;
            }

            for (int i = 0; i < _cut.Count; i++) if (LogCut(_cut[i])) LastCutCount++;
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

        // SetVisible(false) deactivates the GameObject; re-showing must not cut on a held input.
        void OnDisable()
        {
            _armed = false;
        }
    }
}
