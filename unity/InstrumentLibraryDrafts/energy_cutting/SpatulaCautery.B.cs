// SpatulaCautery: monopolar laparoscopic spatula electrode.
//
// Real instrument: a rigid one-piece monopolar electrode with no moving parts. Insulated 5 mm shaft,
// about 33 cm working length, flat paddle with a rounded nose; only the distal few mm of the paddle
// are bare metal. Energised by foot pedal or hand switch. In lap chole it is the flat-blade
// alternative to the L-hook: the face coagulates the liver bed, the edge cuts peritoneum and areolar
// tissue, the blunt nose sweeps tissue off the cystic plate.
//
// Tasks and steps: chole_cvs clear_triangle, expose_cystic_plate (main use), critical_view.
// Not for clip_duct, clip_artery, divide_duct, divide_artery; not used in the FLS tasks.
//
// Tool ID: "hook" (Ids.Hook), the existing monopolar electrode slot on the AGENTS.md 2.3 list.
// Not proposed, no contract change. Telemetry cannot tell it from the hook (same ID, no variant
// field). It replaces the Hook registry entry; a second "hook" entry is skipped by the rack.
//
// Action input (hold LMB or Space, VR trigger): the pedal. Held = energised. The rising edge starts
// a new activation, the falling edge ends it. Press() does nothing. Jaw is always 0, as on Hook.
//
// Events written: cut:<structure_id>, through LogCut only, on the first frame within an activation
// where the structure is under the probe and a task is running. Once per structure per activation.
// Several structures in one frame each get one line, ordered by Id (ordinal). critical_contact:<id>
// comes from InstrumentBase (before the cut line in the same frame, same t). Nothing else.
//
// Sources:
//   https://patents.google.com/patent/US5261905A/en  (spatula width about 1/8 to 3/16 in, gallbladder bed)
//   https://patents.google.com/patent/US5100402A/en  (bare end about 5 mm; face, edge and nose roles)
//   https://accessgudid.nlm.nih.gov/devices/05051223000860  (monopolar spatula electrode, 345 mm)
//
// Training only, not for clinical use.

using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Monopolar spatula electrode (tool ID "hook"). Hold the action input to energise; while
    /// energised, every structure under the probe gets cut:&lt;id&gt; once per activation. The bare
    /// blade tints orange while live, red-orange while live on a critical structure.
    /// </summary>
    public class SpatulaCautery : InstrumentBase
    {
        // Working end, local frame: origin = nose tip, +Z toward the tip, width on X, thickness on Y.
        const float WorkingEnd = 0.010f;       // collar back edge to nose tip
        const float BladeWidth = 0.0035f;      // inside the patent range, under the 5 mm port
        const float BladeThick = 0.0006f;      // assumed
        const float BareLength = 0.006f;       // z -0.006 to 0
        const float NoseRadius = BladeWidth * 0.5f;

        static readonly Color Insulation = new Color(0.15f, 0.15f, 0.17f);
        static readonly Color LiveColor = new Color(1f, 0.55f, 0.1f);      // same as Hook
        static readonly Color LiveCritical = new Color(1f, 0.15f, 0.05f);  // keeps the critical warning visible
        static readonly IdOrder ById = new IdOrder();

        public override string ToolId { get { return Ids.Hook; } }
        public override string DisplayName { get { return "spatula"; } }
        public override string ActionHelp { get { return "hold LMB or Space: energise"; } }
        protected override float TipLength { get { return WorkingEnd; } }
        // On the shaft axis so a roll jump near vertical never changes contact. Reaches the blade's
        // root corners (about 3.49 mm) and the nose (3.0 mm).
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.003f); } }
        protected override float ProbeRadius { get { return 0.0035f; } }

        /// <summary>Electrode live this frame (same name as Hook.Energised).</summary>
        public bool Energised { get; private set; }

        readonly HashSet<AnatomyStructure> _cutThisActivation = new HashSet<AnatomyStructure>();
        readonly List<AnatomyStructure> _scratch = new List<AnatomyStructure>(8);
        bool _liveOnCritical;

        protected override void BuildTip(Transform parent, Color color)
        {
            // Insulation: MakePart, never tinted. Bare metal: MakeTipPart, tinted while live.
            GameObject collar = MakePart(PrimitiveType.Cylinder, "Collar", parent, Insulation);
            collar.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            collar.transform.localScale = new Vector3(0.0042f, 0.001f, 0.0042f);        // z -0.010 to -0.008
            collar.transform.localPosition = new Vector3(0f, 0f, -0.009f);

            GameObject sleeve = MakePart(PrimitiveType.Cube, "Sleeve", parent, Insulation);
            sleeve.transform.localScale = new Vector3(0.0037f, 0.0010f, 0.0025f);      // z -0.008 to -0.0055
            sleeve.transform.localPosition = new Vector3(0f, 0f, -0.00675f);

            float bladeLen = BareLength - NoseRadius;                                     // 0.00425
            GameObject blade = MakeTipPart(PrimitiveType.Cube, "Blade", parent, color);
            blade.transform.localScale = new Vector3(BladeWidth, BladeThick, bladeLen);   // z -0.006 to -0.00175
            blade.transform.localPosition = new Vector3(0f, 0f, -BareLength + bladeLen * 0.5f);

            // Cylinder axis is local Y = blade thickness; diameter = scale.x, height = 2 * scale.y.
            GameObject nose = MakeTipPart(PrimitiveType.Cylinder, "Nose", parent, color);
            nose.transform.localScale = new Vector3(BladeWidth, BladeThick * 0.5f, BladeWidth);
            nose.transform.localPosition = new Vector3(0f, 0f, -NoseRadius);              // front edge at z = 0
        }

        protected override void Tick()
        {
            bool on = ActionHeld;
            if (on && !Energised) _cutThisActivation.Clear(); // rising edge = new activation
            Energised = on;
            _liveOnCritical = false;
            if (!on) return;
            if (Contact == null) return; // nothing under the probe (base just refreshed contacts)

            // Copy first so a CutMade subscriber cannot change what is being enumerated.
            _scratch.Clear();
            var keys = Touching as Dictionary<AnatomyStructure, bool>.KeyCollection;
            if (keys != null) { foreach (AnatomyStructure s in keys) Collect(s); }  // struct enumerator, no allocation
            else { foreach (AnatomyStructure s in Touching) Collect(s); }

            // Same-frame cut lines always in the same order.
            if (_scratch.Count > 1) _scratch.Sort(ById);

            for (int i = 0; i < _scratch.Count; i++)
            {
                // Marked only when the line was written, so an activation that began before
                // task_start still reports its cut once the task runs.
                if (LogCut(_scratch[i])) _cutThisActivation.Add(_scratch[i]);
                if (!Energised) break; // a CutMade subscriber reset the tool
            }
            _scratch.Clear();
        }

        void Collect(AnatomyStructure s)
        {
            if (s == null) return;
            if (s.Critical) _liveOnCritical = true;
            if (!_cutThisActivation.Contains(s)) _scratch.Add(s);
        }

        protected override Color Tint(Color normal)
        {
            if (!Energised) return normal;
            return _liveOnCritical ? LiveCritical : LiveColor;
        }

        protected override void OnReset()
        {
            Energised = false;
            _liveOnCritical = false;
            _cutThisActivation.Clear();
            _scratch.Clear();
        }

        // A hidden tool gets no LateUpdate, so Energised would stay true across a hide that skips
        // ResetTool. Ending the activation here makes the next press after showing a new one.
        void OnDisable()
        {
            Energised = false;
            _liveOnCritical = false;
            _cutThisActivation.Clear();
        }

        sealed class IdOrder : IComparer<AnatomyStructure>
        {
            public int Compare(AnatomyStructure a, AnatomyStructure b)
            {
                return string.CompareOrdinal(a.Id, b.Id);
            }
        }
    }
}
