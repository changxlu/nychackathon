// SpatulaCautery: monopolar laparoscopic spatula electrode.
//
// Real instrument: a rigid one-piece monopolar electrode with no moving parts. Insulated 5 mm
// shaft, about 33 cm working length, ending in a flat paddle with a rounded nose. Only the distal
// few mm of the paddle are bare metal. Current flows from the paddle through the patient to a
// return pad; the surgeon energises it with a foot pedal or hand switch. In lap chole it goes
// through the right-hand working port as the flat-blade alternative to the L-hook: the face
// coagulates the liver bed, the edge cuts peritoneum and areolar tissue, the nose sweeps tissue
// off the cystic plate. Unlike the hook it cannot lift a strand away before burning, so heat goes
// into whatever the blade lies on.
//
// Tasks and steps: chole_cvs clear_triangle, expose_cystic_plate (its main use), critical_view.
// Not for clip_duct, clip_artery, divide_duct, divide_artery. Not used in the FLS tasks.
//
// Tool ID: hook (Ids.Hook), an existing ID on the AGENTS.md 2.3 list, not proposed. It shares the
// slot with Hook: the rack must REPLACE the Hook registry entry (key H), not add a second one
// (the rack skips a duplicate ToolId silently and TelemetryHub refuses a second "hook").
// Telemetry cannot tell spatula from hook; telling them apart would be a contract change.
//
// Action input: hold = foot pedal down = energised (desktop: hold LMB or Space; VR: hold the
// trigger). Rising edge starts an activation, falling edge ends it. A tap (Press) does nothing.
// Jaw is always 0, same as Hook, because the tool ID is the same.
//
// Events written: cut:<structure_id> through InstrumentBase.LogCut, on the first frame of an
// activation where the structure is under the blade probe and a task is running. Once per
// structure per activation; same-frame cuts are ordered by structure ID. Every touched structure
// is cut, not only the reported pose contact, mirroring Hook (so liver-bed work writes cut:liver
// or cut:gallbladder; whether C penalises that is unconfirmed). critical_contact:<id> is written by
// InstrumentBase, never here; in the same frame it precedes the cut line with the same t.
//
// Sources:
//   https://patents.google.com/patent/US5100402A/en  (bare end about 5 mm; face, edge, nose roles)
//   https://patents.google.com/patent/US5261905A/en  (spatula width about 1/8 to 3/16 in)
//   https://accessgudid.nlm.nih.gov/devices/05051223000860  (monopolar spatula electrode, 345 mm)
//
// Training only, not for clinical use.

using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Monopolar spatula electrode on tool ID "hook". Energised while the action input is held;
    /// while energised it writes cut:&lt;id&gt; once per touched structure per activation.
    /// Local frame: origin = nose tip, +Z toward the tip, blade width on X, thickness on Y.
    /// </summary>
    public class SpatulaCautery : InstrumentBase
    {
        // Working end, meters. Width 3.5 mm sits inside the patent's 3.2 to 4.8 mm range and under
        // the 5 mm port; bare length 6 mm is near the patent's ~5 mm; thickness 0.6 mm is assumed.
        const float WorkingEnd = 0.010f;      // collar + sleeve + bare blade
        const float BladeWidth = 0.0035f;
        const float BladeThickness = 0.0006f;
        const float BareLength = 0.006f;      // z -0.006 .. 0
        const float NoseRadius = BladeWidth * 0.5f;
        const float SleeveStart = -0.008f;    // insulating sleeve z -0.008 .. -0.0055 (0.5 mm overlap)
        const float SleeveEnd = -0.0055f;
        const float SleeveWidth = 0.0037f;
        const float SleeveThickness = 0.0010f;
        const float CollarDiameter = 0.0042f; // z -0.010 .. -0.008, a little wider than the base shaft

        // Probe: centre on the shaft axis at mid-blade. Reaches the bare blade's root corners
        // (~3.49 mm) and the nose (3.0 mm). On-axis so a roll jump near vertical never changes contact.
        static readonly Vector3 ProbeCentreLocal = new Vector3(0f, 0f, -0.003f);
        const float ProbeR = 0.0035f;

        // Optional blade-box cut gate: the bare blade's bounding box grown by 0.5 mm.
        const float GateMargin = 0.0005f;
        static readonly Vector3 GateHalfExtents = new Vector3(
            NoseRadius + GateMargin, BladeThickness * 0.5f + GateMargin, BareLength * 0.5f + GateMargin);

        static readonly Color InsulationColor = new Color(0.15f, 0.15f, 0.17f);
        static readonly Color EnergisedColor = new Color(1f, 0.55f, 0.1f);           // same as Hook
        static readonly Color EnergisedCriticalColor = new Color(1f, 0.15f, 0.05f);  // keeps the red warning
        static readonly IdComparer ById = new IdComparer();

        public override string ToolId { get { return Ids.Hook; } }
        public override string DisplayName { get { return "spatula"; } }
        public override string ActionHelp { get { return "hold LMB or Space: energise"; } }
        protected override float TipLength { get { return WorkingEnd; } }
        protected override Vector3 ProbeCenter { get { return ProbeCentreLocal; } }
        protected override float ProbeRadius { get { return ProbeR; } }
        // Jaw and Press are not overridden: Jaw stays 0 like Hook, energising is hold-only.

        /// <summary>Pedal down this frame. Same name as Hook.Energised so VFX or patch code can read either.</summary>
        public bool Energised { get; private set; }

        /// <summary>
        /// Off by default to stay equal to Hook. When on, a touched structure is cut only if it also
        /// overlaps the bare blade's box, so an energised blade hovering ~3 mm over a thin tube does
        /// not cut it. Contact and critical_contact stay sphere-based (the base class owns them).
        /// </summary>
        public bool BladeBoxGate;

        readonly HashSet<AnatomyStructure> _cutThisActivation = new HashSet<AnatomyStructure>();
        readonly List<AnatomyStructure> _scratch = new List<AnatomyStructure>(8);
        readonly List<AnatomyStructure> _inBox = new List<AnatomyStructure>(8);
        readonly Collider[] _boxHits = new Collider[32];
        bool _touchingCritical;

        protected override void BuildTip(Transform parent, Color color)
        {
            // Insulation is MakePart (stays dark); bare metal is MakeTipPart (tinted per frame), so
            // the learner sees which part is live. Cube size = scale; Cylinder diameter = scale.x,
            // height = 2 * scale.y. No scale component is ever 0.
            GameObject collar = MakePart(PrimitiveType.Cylinder, "Collar", parent, InsulationColor);
            collar.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            collar.transform.localScale = new Vector3(CollarDiameter, (SleeveStart + WorkingEnd) * 0.5f, CollarDiameter);
            collar.transform.localPosition = new Vector3(0f, 0f, (-WorkingEnd + SleeveStart) * 0.5f);

            GameObject sleeve = MakePart(PrimitiveType.Cube, "Sleeve", parent, InsulationColor);
            sleeve.transform.localScale = new Vector3(SleeveWidth, SleeveThickness, SleeveEnd - SleeveStart);
            sleeve.transform.localPosition = new Vector3(0f, 0f, (SleeveStart + SleeveEnd) * 0.5f);

            // Flat blade from the root of the bare metal to the centre of the nose disc.
            float bladeLen = BareLength - NoseRadius;
            GameObject blade = MakeTipPart(PrimitiveType.Cube, "Blade", parent, color);
            blade.transform.localScale = new Vector3(BladeWidth, BladeThickness, bladeLen);
            blade.transform.localPosition = new Vector3(0f, 0f, -BareLength + bladeLen * 0.5f);

            // Rounded nose: a disc whose axis (local Y) is the blade thickness; its front edge is z = 0.
            GameObject nose = MakeTipPart(PrimitiveType.Cylinder, "Nose", parent, color);
            nose.transform.localScale = new Vector3(BladeWidth, BladeThickness * 0.5f, BladeWidth);
            nose.transform.localPosition = new Vector3(0f, 0f, -NoseRadius);
        }

        protected override void Tick()
        {
            bool on = ActionHeld;
            if (on && !Energised) _cutThisActivation.Clear(); // rising edge = new activation
            Energised = on;
            _touchingCritical = false;
            if (!on) return;

            if (BladeBoxGate) CollectBladeBox();

            // Copy first: a CutMade subscriber must not change the collection being enumerated.
            _scratch.Clear();
            Dictionary<AnatomyStructure, bool>.KeyCollection keys =
                Touching as Dictionary<AnatomyStructure, bool>.KeyCollection;
            if (keys != null)
            {
                foreach (AnatomyStructure s in keys) Consider(s); // struct enumerator, no allocation
            }
            else
            {
                foreach (AnatomyStructure s in Touching) Consider(s);
            }

            // Deterministic order for same-frame cut lines (autopilot and replay tests).
            if (_scratch.Count > 1) _scratch.Sort(ById);

            // Marked only when the line was written, so an activation that began before task_start
            // still writes its cut once the task runs, if the blade is still on the structure.
            for (int i = 0; i < _scratch.Count; i++)
                if (LogCut(_scratch[i])) _cutThisActivation.Add(_scratch[i]);
            _scratch.Clear();
        }

        void Consider(AnatomyStructure s)
        {
            if (s == null) return; // destroyed this frame
            if (s.Critical) _touchingCritical = true;
            if (_cutThisActivation.Contains(s)) return;
            if (BladeBoxGate && !_inBox.Contains(s)) return; // stays pending for this activation
            _scratch.Add(s);
        }

        void CollectBladeBox()
        {
            _inBox.Clear();
            Vector3 centre = transform.TransformPoint(ProbeCentreLocal);
            int n = Physics.OverlapBoxNonAlloc(centre, GateHalfExtents, _boxHits, transform.rotation,
                                               ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider col = _boxHits[i];
                _boxHits[i] = null;
                if (col == null) continue;
                AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
                if (s != null && !_inBox.Contains(s)) _inBox.Add(s);
            }
        }

        protected override Color Tint(Color normal)
        {
            if (!Energised) return normal;
            return _touchingCritical ? EnergisedCriticalColor : EnergisedColor;
        }

        protected override void OnReset()
        {
            Energised = false;
            _touchingCritical = false;
            _cutThisActivation.Clear();
            _scratch.Clear();
            _inBox.Clear();
        }

        // A hidden tool gets no LateUpdate, so without this Energised could stay true while hidden
        // and a re-show with the input held would continue the old activation. Withdrawn = pedal up.
        void OnDisable()
        {
            Energised = false;
            _touchingCritical = false;
            _cutThisActivation.Clear();
        }

        // Cached comparer: List.Sort(Comparison) wraps the delegate in a new comparer on Mono.
        sealed class IdComparer : IComparer<AnatomyStructure>
        {
            public int Compare(AnatomyStructure a, AnatomyStructure b)
            {
                return string.CompareOrdinal(a.Id, b.Id);
            }
        }
    }
}
