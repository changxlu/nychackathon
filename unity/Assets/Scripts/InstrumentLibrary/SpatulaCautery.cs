// SpatulaCautery: monopolar laparoscopic spatula electrode.
//
// Real instrument: a rigid one-piece monopolar electrode with no moving parts. Insulated 5 mm
// shaft, about 33 cm working length, ending in a flat paddle with a rounded nose. Only the distal
// few mm of the paddle are bare metal. Current flows from the paddle through the patient to a
// return pad; the surgeon energises it with a foot pedal or hand switch. In lap chole it goes
// through the surgeon's right-hand port (epigastric, in the American four-port setup) as the
// flat-blade alternative to the L-hook. Clinically the face coagulates the liver bed, the edge cuts
// peritoneum and areolar tissue, the nose sweeps tissue off the cystic plate; unlike the hook it
// cannot lift a strand away before burning, so heat goes into whatever the blade lies on.
//
// Sim simplifications: no roll (the shaft is aimed with +Y up, so face versus edge cannot be
// presented), no cut versus coag mode, no dwell time (one cut per structure per activation however
// long the pedal is held), and re-sweeping a structure within one activation is not logged again.
//
// Tasks and steps: chole_cvs clear_triangle, expose_cystic_plate (the closest listed step to its
// main use, taking the gallbladder off the liver bed after division, which has no chole_cvs step),
// critical_view. Not for clip_duct, clip_artery, divide_duct, divide_artery. Not used in FLS tasks.
//
// Tool ID: hook (Ids.Hook), an existing ID on the AGENTS.md 2.3 list, not proposed, no contract
// change. It shares the slot with Hook: the rack must REPLACE the Hook registry entry (key H), not
// add a second one (the rack skips a duplicate ToolId silently and TelemetryHub refuses a second
// "hook"). Telemetry cannot tell spatula from hook; telling them apart would be a contract change
// (a tool-variant field in the session header, B's Contract 2, needs C's OK).
// Main-session code asking "is the electrode live" should test
// ToolId == Ids.Hook && ActionHeld && Visible, not `is Hook` (this class is not a Hook subclass).
//
// Action input: hold = foot pedal down = energised (desktop: hold LMB or Space; VR: hold the
// trigger). Rising edge starts an activation, falling edge ends it. A tap (Press) does nothing.
// Jaw is always 0, same as the lane3 Hook (see the main-tree note before changing it).
//
// Events written: cut:<structure_id> through InstrumentBase.LogCut, on the first frame of an
// activation where the structure is in the cut zone and a task is running. Once per structure per
// activation; same-frame cuts are ordered by structure ID (ordinal). Cut zone: the bare blade's box
// grown by 0.5 mm (BladeBoxGate, on by default), so a live blade hovering over a thin tube logs no
// cut; with the gate off it is the probe sphere (about 3.2 mm off each face, the lane3 Hook's
// reach). Contact and critical_contact:<id> stay sphere-based and are written by InstrumentBase,
// never here; in the same frame critical_contact precedes the cut line with the same t.
// Energy injury: cut:cystic_duct, cut:cystic_artery or cut:common_bile_duct with tool hook is a
// thermal injury, not a division. It must never complete divide_duct or divide_artery or count as
// a division; step logic and C must check the tool field. Liver-bed work writes cut:liver or
// cut:gallbladder, meaning "energy applied", not an error; whether C reads it so is unconfirmed.
//
// Main-tree note (needs the lead's decision; not done here because this step forbids writing
// critical_contact): on main, InstrumentBase writes no critical_contact and Hook writes it itself
// while energised (CriticalContactLatch, 0.25 s release), writes no cut, reports jaw 0 energised
// and 1 otherwise, and probes a 1.5 mm tip. Registered on main unchanged, this class writes cuts
// main's hook does not and no critical_contact. Port before registering there: no LogCut; when not
// energised latch.Clear(); when energised latch.Touch(s, ToolId, Time.unscaledTime) for each
// structure in the cut zone, then latch.Expire(now); Jaw => Energised ? 0f : 1f. The Touching loop
// already compiles against both base versions.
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
    /// while energised it writes cut:&lt;id&gt; once per structure in the cut zone per activation.
    /// The bare blade tints orange while live and pulses white-hot while live on a critical
    /// structure (the base's steady red means a passive touch).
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

        // Blade-box cut zone: the bare blade's bounding box grown by 0.5 mm, same centre as the probe.
        // Like the sphere it tests collider surfaces, so a blade buried wholly inside a closed mesh is
        // found again when it crosses the surface on the way out.
        const float GateMargin = 0.0005f;
        static readonly Vector3 GateHalfExtents = new Vector3(
            NoseRadius + GateMargin, BladeThickness * 0.5f + GateMargin, BareLength * 0.5f + GateMargin);

        const float PulseHz = 4f;             // energised-on-critical pulse, unscaled time
        static readonly Color InsulationColor = new Color(0.15f, 0.15f, 0.17f);
        static readonly Color EnergisedColor = new Color(1f, 0.55f, 0.1f);    // same as Hook
        static readonly Color WhiteHotColor = new Color(1f, 0.95f, 0.85f);    // pulses against red
        static readonly IdComparer ById = new IdComparer();

        public override string ToolId { get { return Ids.Hook; } }
        public override string DisplayName { get { return "spatula"; } }
        public override string ActionHelp { get { return "hold LMB or Space: energise"; } }
        protected override float TipLength { get { return WorkingEnd; } }
        protected override Vector3 ProbeCenter { get { return ProbeCentreLocal; } }
        protected override float ProbeRadius { get { return ProbeR; } }
        // Jaw and Press are not overridden: Jaw stays 0 like the lane3 Hook, energising is hold-only.

        /// <summary>Pedal down this frame. Same name as Hook.Energised so VFX or patch code can read either.</summary>
        public bool Energised { get; private set; }

        /// <summary>
        /// On by default: a touched structure is cut only if it also overlaps the bare blade's box,
        /// so an energised blade hovering ~3 mm over a thin tube does not log a cut. Off: the cut
        /// zone is the whole probe sphere (the lane3 Hook's reach). Contact and critical_contact stay
        /// sphere-based (the base class owns them).
        /// </summary>
        public bool BladeBoxGate = true;

        readonly HashSet<AnatomyStructure> _cutThisActivation = new HashSet<AnatomyStructure>();
        readonly List<AnatomyStructure> _scratch = new List<AnatomyStructure>(8);
        readonly List<AnatomyStructure> _inBox = new List<AnatomyStructure>(8);
        readonly Collider[] _boxHits = new Collider[32];
        bool _burningCritical; // energised and a critical structure is in the cut zone this frame

        protected override void BuildTip(Transform parent, Color color)
        {
            // Insulation is MakePart (stays dark); bare metal is MakeTipPart (tinted per frame), so
            // the learner sees which part is live. Cube size = scale; Cylinder diameter = scale.x,
            // height = 2 * scale.y. No scale component is ever 0.
            GameObject collar = MakePart(PrimitiveType.Cylinder, "Collar", parent, InsulationColor);
            collar.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            collar.transform.localScale = new Vector3(CollarDiameter, (WorkingEnd + SleeveStart) * 0.5f, CollarDiameter); // 0.001
            collar.transform.localPosition = new Vector3(0f, 0f, (-WorkingEnd + SleeveStart) * 0.5f);                   // -0.009

            GameObject sleeve = MakePart(PrimitiveType.Cube, "Sleeve", parent, InsulationColor);
            sleeve.transform.localScale = new Vector3(SleeveWidth, SleeveThickness, SleeveEnd - SleeveStart);           // 0.0025 long
            sleeve.transform.localPosition = new Vector3(0f, 0f, (SleeveStart + SleeveEnd) * 0.5f);                     // -0.00675

            // Flat blade from the root of the bare metal to the centre of the nose disc.
            float bladeLen = BareLength - NoseRadius;                                                                   // 0.00425
            GameObject blade = MakeTipPart(PrimitiveType.Cube, "Blade", parent, color);
            blade.transform.localScale = new Vector3(BladeWidth, BladeThickness, bladeLen);
            blade.transform.localPosition = new Vector3(0f, 0f, -BareLength + bladeLen * 0.5f);                         // -0.003875

            // Rounded nose: a disc whose axis (local Y) is the blade thickness; its front edge is z = 0.
            GameObject nose = MakeTipPart(PrimitiveType.Cylinder, "Nose", parent, color);
            nose.transform.localScale = new Vector3(BladeWidth, BladeThickness * 0.5f, BladeWidth);
            nose.transform.localPosition = new Vector3(0f, 0f, -NoseRadius);                                            // -0.00175
        }

        protected override void Tick()
        {
            bool on = ActionHeld;
            if (on && !Energised) _cutThisActivation.Clear(); // rising edge = new activation
            Energised = on;
            _burningCritical = false;
            if (!on) return;
            // Contact is null exactly when the probe found no structure (contacts were refreshed just
            // before Tick, in both base versions), so skip the work, including the box query.
            if (Contact == null) return;

            if (BladeBoxGate) CollectBladeBox();

            // Copy first: a CutMade subscriber must not change the collection being enumerated.
            // Touching is a Dictionary KeyCollection on the lane3 base and an IReadOnlyList on main;
            // casting through object compiles against both and allocates nothing on either.
            _scratch.Clear();
            object touching = Touching;
            IReadOnlyList<AnatomyStructure> list = touching as IReadOnlyList<AnatomyStructure>;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++) Consider(list[i]);
            }
            else
            {
                Dictionary<AnatomyStructure, bool>.KeyCollection keys =
                    touching as Dictionary<AnatomyStructure, bool>.KeyCollection;
                if (keys != null)
                {
                    foreach (AnatomyStructure s in keys) Consider(s); // struct enumerator, no allocation
                }
                else
                {
                    foreach (AnatomyStructure s in Touching) Consider(s);
                }
            }

            // Deterministic order for same-frame cut lines (autopilot and replay tests).
            if (_scratch.Count > 1) _scratch.Sort(ById);

            // Marked only when the line was written, so an activation that began before task_start
            // still writes its cut once the task runs, if the blade is still on the structure.
            // Read the element before LogCut: a CutMade subscriber may reset or hide this tool, which
            // ends the activation (Energised false); the loop then stops without touching the list.
            for (int i = 0; i < _scratch.Count; i++)
            {
                AnatomyStructure s = _scratch[i];
                bool written = LogCut(s);
                if (!Energised) break;
                if (written) _cutThisActivation.Add(s);
            }
            _scratch.Clear();
        }

        void Consider(AnatomyStructure s)
        {
            if (s == null) return; // destroyed this frame
            bool inZone = !BladeBoxGate || _inBox.Contains(s);
            if (!inZone) return; // stays pending for this activation
            if (s.Critical) _burningCritical = true;
            if (_cutThisActivation.Contains(s)) return;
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
            if (!_burningCritical) return EnergisedColor;
            // Pulse red to white-hot so "burning a critical structure" differs from the base's steady
            // red for a passive critical touch. Unscaled time: frame-rate and timeScale independent.
            float k = Mathf.PingPong(Time.unscaledTime * PulseHz * 2f, 1f);
            return Color.Lerp(Color.red, WhiteHotColor, k);
        }

        protected override void OnReset()
        {
            // _scratch is not cleared here: Tick owns it and clears it after its loop, so a reset
            // raised from a CutMade subscriber cannot shrink the list Tick is reading.
            Energised = false;
            _burningCritical = false;
            _cutThisActivation.Clear();
            _inBox.Clear();
        }

        // A hidden tool gets no LateUpdate, so without this Energised could stay true while hidden
        // and a re-show with the input held would continue the old activation. Withdrawn = pedal up.
        // InstrumentBase has no OnDisable in either base version; if it ever adds one, merge it here.
        void OnDisable()
        {
            Energised = false;
            _burningCritical = false;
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
