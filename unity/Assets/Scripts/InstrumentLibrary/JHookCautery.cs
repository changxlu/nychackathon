// JHookCautery: monopolar laparoscopic J-hook electrode.
//
// Real instrument: a one-piece monopolar electrode with no moving parts. A 5 mm insulated stainless
// shaft (working length about 27 to 36 cm) ends in a bare wire bent into a J (a 180 degree crook whose
// free end points back toward the surgeon). It is passed through a cannula with an inner diameter over
// 5 mm and powered from an electrosurgical generator by hand or foot switch, with a patient return pad.
// The L-hook (Hook.cs) is its sibling: same shaft, a 90 degree limb in place of the crook.
//
// Use in training: chole_cvs, steps clear_triangle (hook up and divide peritoneum and areolar tissue in
// the hepatocystic triangle), expose_cystic_plate (lower gallbladder off the liver bed, so cut:gallbladder
// and cut:liver are expected there) and critical_view (reached through the hook dissection; step_complete
// comes from task logic, never from this class). Clip and divide steps belong to clip_applier and
// scissors. Not used in fls_peg_transfer or fls_pattern_cut.
//
// Tool ID: "hook" (Ids.Hook), on the AGENTS.md 2.3 list, NOT proposed. Same ID as the L-hook, so telemetry
// cannot tell J from L, and InstrumentRack (keyed by ToolId) can hold only one of them at a time.
//
// Action input (LMB or Space on desktop, trigger in VR) = the activation switch. HOLD = energised,
// RELEASE = off at once. Press() is not used: a toggle would leave current on after release. Each new
// press is a new activation. No dwell timer or power level (the closed event list carries neither).
// Jaw is always 0 (no jaws), force is always null (base), as in Hook.cs.
//
// Events written:
//   cut:<structure_id>  by this class, while energised, for each structure inside the probe sphere,
//                       once per structure per activation, and only while a task runs (LogCut). A
//                       structure is marked done only when the line was actually written, so an
//                       activation that began before task_start still reports once the task runs.
//   critical_contact:<structure_id> is written by InstrumentBase alone, once per contact entry with a
//                       critical structure, energised or not. This class never writes it. An energised
//                       touch of a critical tube therefore gives both critical_contact and cut.
//   Nothing else: no step_complete, clip_placed, drop, task or overlay events.
// A hook cut:gallbladder is ambiguous (normal plate dissection or wall perforation look the same), so
// scoring must not treat every one as an injury.
//
// Contact probe: one sphere at the centre of the J curve, radius 2.5 mm, covering the whole crook,
// the free end and the distal ~2 mm of the stem. The rest of the stem and the collar are not probed.
// Known limits (not fixable here): the sphere is 5 mm wide across a 1 mm thick J, so tissue up to ~2 mm
// beside the J plane counts as touched; non-convex MeshColliders are surfaces, so a tip pushed deep inside
// an organ without touching triangles reads no contact; fast VR flicks can skip a thin tube between frames.
//
// Tip geometry (wire 1.0 mm, crook centreline radius 1.5 mm, 2 mm inner gap, 4 mm outer width, 1.2 mm
// return limb) is an engineering estimate sized to pass a 5 mm cannula: no maker drawing was found.
// The artery (r 1.25 mm) and duct (r 2 mm) do not fit inside the crook, which is realistic: a J-hook
// takes thin tissue strands, not vessels.
//
// Sources:
//   https://fda.innolitics.com/device/K142868  (5 mm J-hook electrode, insulated shaft, J-shaped metal
//       tip, cannula ID > 5 mm)
//   https://www.ncbi.nlm.nih.gov/pmc/articles/PMC8226039/  (hook dissection needs cautery to work)
//   https://www.springermedicine.com/should-high-frequency-electrosurgery-be-discouraged-during-lapar/21147274
//       (short activations, no energy near metal clips)
//
// Original code, no third-party source adapted.
// Training only, not for clinical use.

using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Monopolar J-hook electrode (tool ID "hook"). Same energise and cut rules as Hook: energised while
    /// the action input is held; while energised it writes cut:&lt;id&gt; once per touched structure per
    /// activation, only while a task runs. Jaw is always 0. critical_contact comes from InstrumentBase.
    /// Origin = the tip plane on the shaft axis, +Z toward the tip; the crook hangs toward local -Y
    /// (the base orients the tool with LookRotation(dir, up), there is no roll input) and its free end
    /// points proximally (-Z), so "crook under the strand, lift toward world up" is the natural move.
    /// </summary>
    public class JHookCautery : InstrumentBase
    {
        // ---- tip geometry, meters (estimates, see header) ----
        const float WireDiameter = 0.0010f;
        const float CurveRadius = 0.0015f;     // J centreline radius
        const float ReturnLength = 0.0012f;    // free limb after the 180 degree curve, pointing -Z
        const float CollarLength = 0.005f;     // insulating collar, z -0.012 to -0.007
        const float CollarDiameter = 0.003f;
        const int CurveSegments = 6;           // 30 degree chords; knuckle spheres fill the joints
        const float JTipLength = 0.012f;       // collar start to the J belly

        static readonly Color CollarColor = new Color(0.15f, 0.15f, 0.17f);
        static readonly Color EnergisedColor = new Color(1f, 0.55f, 0.1f);

        public override string ToolId { get { return Ids.Hook; } }
        public override string DisplayName { get { return "J-hook"; } }
        public override string ActionHelp { get { return "hold LMB or Space: energise"; } }
        protected override float TipLength { get { return JTipLength; } }
        // Centre of the J curve. Radius covers the curve (1.5 mm + 0.5 mm wire = 2.0 mm) and the free
        // end at (0, -3.0, -2.7) mm, which sits 1.92 mm + 0.5 mm = 2.42 mm from the centre.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, -CurveRadius, -CurveRadius); } }
        protected override float ProbeRadius { get { return 0.0025f; } }

        /// <summary>Current is on this frame (the action input is held and the tool is shown).</summary>
        public bool Energised { get; private set; }

        // Structures already cut in the current activation (one hold of the action input).
        readonly HashSet<AnatomyStructure> _cutThisActivation = new HashSet<AnatomyStructure>();
        // Copy of Touching taken before LogCut: LogCut raises the static CutMade event, and a handler
        // that calls ResetTool or RefreshNow on this tool would change the base's contact dictionary
        // while it is being enumerated. 32 = the base's overlap buffer, so the list never grows.
        readonly List<AnatomyStructure> _snapshot = new List<AnatomyStructure>(32);

        protected override void BuildTip(Transform parent, Color color)
        {
            float dw = WireDiameter;
            float rc = CurveRadius;

            // (1) Insulating collar where the wire leaves the shaft (not tinted, not live metal).
            GameObject collar = MakePart(PrimitiveType.Cylinder, "Collar", parent, CollarColor);
            collar.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            collar.transform.localScale = new Vector3(CollarDiameter, CollarLength * 0.5f, CollarDiameter);
            collar.transform.localPosition = new Vector3(0f, 0f, -JTipLength + CollarLength * 0.5f);

            // (2) Straight stem on the shaft axis, from the collar start to where the curve begins (z = -Rc).
            float stemLength = JTipLength - rc;
            GameObject stem = WirePart(PrimitiveType.Cylinder, "Stem", parent, color);
            stem.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            stem.transform.localScale = new Vector3(dw, stemLength * 0.5f, dw);
            stem.transform.localPosition = new Vector3(0f, 0f, -(JTipLength + rc) * 0.5f);

            // (3) 180 degree curve as chords, in the local Y-Z plane. P(0) joins the stem with tangent +Z,
            // P(PI/2) = (0, -Rc, 0) is the distal belly (the most distal metal), P(PI) has tangent -Z.
            // Unity cylinder axis = local Y, height = 2 * scale.y.
            float step = Mathf.PI / CurveSegments;
            for (int i = 0; i < CurveSegments; i++)
            {
                Vector3 pa = CurvePoint(i * step);
                Vector3 pb = CurvePoint((i + 1) * step);
                Vector3 chord = pb - pa;
                GameObject seg = WirePart(PrimitiveType.Cylinder, "Curve" + i, parent, color);
                seg.transform.localPosition = (pa + pb) * 0.5f;
                seg.transform.localRotation = Quaternion.FromToRotation(Vector3.up, chord.normalized);
                seg.transform.localScale = new Vector3(dw, chord.magnitude * 0.5f, dw);
            }

            // (4) Knuckle spheres at every chord joint, so the outer side of the bend has no notches.
            for (int i = 0; i <= CurveSegments; i++)
            {
                GameObject knuckle = WirePart(PrimitiveType.Sphere, "Knuckle" + i, parent, color);
                knuckle.transform.localPosition = CurvePoint(i * step);
                knuckle.transform.localScale = new Vector3(dw, dw, dw);
            }

            // (5) Return limb: the free end of the J, parallel to the stem, pointing back up the shaft.
            GameObject ret = WirePart(PrimitiveType.Cylinder, "Return", parent, color);
            ret.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ret.transform.localScale = new Vector3(dw, ReturnLength * 0.5f, dw);
            ret.transform.localPosition = new Vector3(0f, -2f * rc, -rc - ReturnLength * 0.5f);

            // (6) Rounded free end.
            GameObject cap = WirePart(PrimitiveType.Sphere, "FreeEnd", parent, color);
            cap.transform.localPosition = new Vector3(0f, -2f * rc, -rc - ReturnLength);
            cap.transform.localScale = new Vector3(dw, dw, dw);
        }

        /// <summary>Point on the J centreline at angle th (0 = stem end, PI = return-limb end).</summary>
        static Vector3 CurvePoint(float th)
        {
            return new Vector3(0f, -CurveRadius + CurveRadius * Mathf.Cos(th), -CurveRadius + CurveRadius * Mathf.Sin(th));
        }

        /// <summary>Tinted bare-metal part. mm-thin parts flicker in shadow cascades, so they cast none.</summary>
        GameObject WirePart(PrimitiveType type, string partName, Transform parent, Color color)
        {
            GameObject go = MakeTipPart(type, partName, parent, color);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        protected override void Tick()
        {
            bool on = ActionHeld;
            if (on && !Energised) _cutThisActivation.Clear(); // new activation (new press of the switch)
            Energised = on;
            if (!Energised) return;

            SnapshotTouching();
            for (int i = 0; i < _snapshot.Count; i++)
            {
                AnatomyStructure s = _snapshot[i];
                if (s == null || _cutThisActivation.Contains(s)) continue;
                // Marked only when the line was written (LogCut is false while no task runs).
                if (LogCut(s)) _cutThisActivation.Add(s);
                // A CutMade handler may have reset or hidden this tool; stop this frame's activation if so.
                if (!Energised) break;
            }
            _snapshot.Clear();
        }

        /// <summary>Copies Touching into _snapshot without per-frame garbage.</summary>
        void SnapshotTouching()
        {
            _snapshot.Clear();
            IEnumerable<AnatomyStructure> touching = Touching;
            if (touching == null) return;
            // The base exposes its dictionary's key collection; enumerating it as the concrete type uses
            // the struct enumerator (no boxing). Fall back to the interface if the base ever changes.
            Dictionary<AnatomyStructure, bool>.KeyCollection keys = touching as Dictionary<AnatomyStructure, bool>.KeyCollection;
            if (keys != null)
            {
                foreach (AnatomyStructure s in keys) _snapshot.Add(s);
            }
            else
            {
                foreach (AnatomyStructure s in touching) _snapshot.Add(s);
            }
        }

        protected override Color Tint(Color normal)
        {
            // Same as Hook.cs: orange while current flows. This replaces the red critical-contact cue
            // while energised; the critical_contact event is still written by the base.
            return Energised ? EnergisedColor : normal;
        }

        protected override void OnReset()
        {
            Energised = false;
            _cutThisActivation.Clear();
        }

        // A hidden tool cannot carry current. SetVisible(false) deactivates the GameObject, so Tick stops;
        // without this a hold spanning a hide would resume the old activation on re-show.
        void OnDisable()
        {
            Energised = false;
            _cutThisActivation.Clear();
        }
    }
}
