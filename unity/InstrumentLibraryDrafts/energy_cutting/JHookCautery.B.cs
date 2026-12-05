// JHookCautery: monopolar laparoscopic J-hook electrode for the surgical training simulator.
//
// Real instrument: a one-piece monopolar electrode with no moving parts. A 5 mm insulated stainless
// shaft carries a bare wire tip bent into a J (a curled crook), driven by an electrosurgical generator
// through a hand or foot switch, with a patient return pad. Sibling of the L-hook (Hook.cs): same shaft,
// a 180 degree crook in place of the 90 degree limb. Tip dimensions are engineering estimates sized to
// pass a 5 mm cannula (no maker drawing found): wire 1.0 mm, crook centreline radius 1.5 mm, 2.0 mm
// inner gap, 1.2 mm return limb pointing back toward the shaft.
//
// Tasks and steps: chole_cvs clear_triangle (hook up and divide peritoneum and areolar tissue),
// expose_cystic_plate (free the lower gallbladder from the liver bed), and the dissection that leads
// to critical_view. Clip and divide steps belong to clip_applier and scissors. Not used in
// fls_peg_transfer or fls_pattern_cut.
//
// Tool ID: "hook" (Ids.Hook), existing ID on the contract list, not proposed. Telemetry cannot tell
// this J from the L-hook; InstrumentRack holds one "hook" at a time, so the main B session decides
// which one is registered.
//
// Action input (LMB or Space on desktop, trigger in VR) = the activation switch. HOLD = energised,
// RELEASE = off at once. No toggle (current left on after release is unsafe), no dwell timer, no power
// levels. Jaw is always 0 (no jaws), force is always null (base).
//
// Events written by this class: cut:<structure_id>, via InstrumentBase.LogCut, while energised and
// the structure is under the contact probe, once per structure per activation (one hold), only while
// a task runs. A structure is marked done only when the line was actually written, so a hold that
// began before task_start still reports once the task runs. critical_contact:<structure_id> is written
// by InstrumentBase on contact entry with a critical structure, energised or not; this class never
// writes it. No other events. Same energise and cut rules as Hook.cs.
//
// Sources:
//   https://fda.innolitics.com/device/K142868 (5 mm J-hook electrode, insulated shaft, cannula ID > 5 mm)
//   https://patents.google.com/patent/US5100402 (laparoscopic hook electrode, rotate to change direction)
//   https://www.springermedicine.com/should-high-frequency-electrosurgery-be-discouraged-during-lapar/21147274
//     (short activations, no energy near metal clips)
//
// Training only, not for clinical use.

using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Monopolar J-hook (tool ID "hook"). Energised while the action input is held. While energised
    /// it writes cut:&lt;id&gt; for each structure under the probe, once per structure per activation.
    /// Jaw is always 0. critical_contact comes from InstrumentBase. The probe sphere sits at the centre
    /// of the J curve and covers the whole crook, including the free end.
    /// </summary>
    public class JHookCautery : InstrumentBase
    {
        // Tip geometry, meters. Origin = tip plane on the shaft axis, +Z toward the tip, the J hangs to -Y.
        const float WireDiameter = 0.0010f;
        const float CurveRadius = 0.0015f;    // J centreline radius
        const float ReturnLength = 0.0012f;   // return limb, points proximally (-Z)
        const float CollarLength = 0.005f;    // insulating collar, z -0.012 to -0.007
        const float CollarDiameter = 0.003f;
        const int CurveSegments = 6;          // 30 degree segments over the 180 degree crook
        const float TipLen = 0.012f;

        static readonly Color EnergisedColor = new Color(1f, 0.55f, 0.1f);
        static readonly Color CollarColor = new Color(0.15f, 0.15f, 0.17f);

        public override string ToolId { get { return Ids.Hook; } }
        public override string DisplayName { get { return "J-hook"; } }
        public override string ActionHelp { get { return "hold LMB or Space: energise"; } }
        protected override float TipLength { get { return TipLen; } }
        // Centre of the J curve. Radius 2.5 mm reaches the outer wire surface everywhere on the crook
        // (1.5 + 0.5 = 2.0 mm) and the free-end cap (about 2.42 mm).
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, -CurveRadius, -CurveRadius); } }
        protected override float ProbeRadius { get { return 0.0025f; } }

        /// <summary>True while the action input is held (and the tool is shown).</summary>
        public bool Energised { get; private set; }

        readonly HashSet<AnatomyStructure> _cutThisActivation = new HashSet<AnatomyStructure>();
        // Copy of Touching taken before LogCut: LogCut raises the static CutMade event, and a handler
        // that resets or refreshes this tool would otherwise change the dictionary mid-enumeration.
        readonly List<AnatomyStructure> _snapshot = new List<AnatomyStructure>(8);

        protected override void BuildTip(Transform parent, Color color)
        {
            // (1) Insulating collar where the wire leaves the shaft (not tinted).
            GameObject collar = MakePart(PrimitiveType.Cylinder, "Collar", parent, CollarColor);
            collar.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            collar.transform.localScale = new Vector3(CollarDiameter, CollarLength * 0.5f, CollarDiameter);
            collar.transform.localPosition = new Vector3(0f, 0f, -TipLen + CollarLength * 0.5f);

            // (2) Straight stem from the collar base to where the curve starts, z -0.012 to -Rc.
            GameObject stem = WirePart(PrimitiveType.Cylinder, "Stem", parent, color);
            stem.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            stem.transform.localScale = new Vector3(WireDiameter, (TipLen - CurveRadius) * 0.5f, WireDiameter);
            stem.transform.localPosition = new Vector3(0f, 0f, -(TipLen + CurveRadius) * 0.5f);

            // (3) Curve: chord cylinders from P(0) (meets the stem, tangent +Z) through P(PI/2)
            // (distal belly) to P(PI) (tangent -Z). Unity cylinder axis = local Y, height = 2 * scale.y.
            for (int i = 0; i < CurveSegments; i++)
            {
                Vector3 pa = CurvePoint(i * Mathf.PI / CurveSegments);
                Vector3 pb = CurvePoint((i + 1) * Mathf.PI / CurveSegments);
                Vector3 d = pb - pa;
                GameObject seg = WirePart(PrimitiveType.Cylinder, "Curve" + i, parent, color);
                seg.transform.localPosition = (pa + pb) * 0.5f;
                seg.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
                seg.transform.localScale = new Vector3(WireDiameter, d.magnitude * 0.5f, WireDiameter);
            }

            // (4) Knuckle spheres at every joint, so the outer side of the crook has no notches.
            for (int i = 0; i <= CurveSegments; i++)
            {
                GameObject k = WirePart(PrimitiveType.Sphere, "Knuckle" + i, parent, color);
                k.transform.localPosition = CurvePoint(i * Mathf.PI / CurveSegments);
                k.transform.localScale = new Vector3(WireDiameter, WireDiameter, WireDiameter);
            }

            // (5) Return limb from P(PI) back toward the shaft.
            GameObject ret = WirePart(PrimitiveType.Cylinder, "Return", parent, color);
            ret.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ret.transform.localScale = new Vector3(WireDiameter, ReturnLength * 0.5f, WireDiameter);
            ret.transform.localPosition = new Vector3(0f, -2f * CurveRadius, -CurveRadius - ReturnLength * 0.5f);

            // (6) Rounded free end.
            GameObject cap = WirePart(PrimitiveType.Sphere, "FreeEnd", parent, color);
            cap.transform.localPosition = new Vector3(0f, -2f * CurveRadius, -CurveRadius - ReturnLength);
            cap.transform.localScale = new Vector3(WireDiameter, WireDiameter, WireDiameter);
        }

        /// <summary>Point on the J centreline, th = 0 at the stem end, PI at the return limb.</summary>
        static Vector3 CurvePoint(float th)
        {
            return new Vector3(0f, -CurveRadius + CurveRadius * Mathf.Cos(th), -CurveRadius + CurveRadius * Mathf.Sin(th));
        }

        /// <summary>Tinted millimetre wire part; no shadow, so it does not flicker in shadow cascades.</summary>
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
            if (on && !Energised) _cutThisActivation.Clear(); // a new press is a new activation
            Energised = on;
            if (!on) return;

            // LogCut writes nothing without a running task; skip the walk (and its enumerator) then.
            TelemetryHub hub = TelemetryHub.Instance;
            if (hub == null || !hub.TaskRunning) return;

            _snapshot.Clear();
            foreach (AnatomyStructure s in Touching) _snapshot.Add(s);

            for (int i = 0; i < _snapshot.Count; i++)
            {
                AnatomyStructure s = _snapshot[i];
                if (s == null || _cutThisActivation.Contains(s)) continue;
                // Marked only when the line was written.
                if (LogCut(s)) _cutThisActivation.Add(s);
                // A CutMade handler may have reset this tool; stop if it switched us off.
                if (!Energised) break;
            }
            _snapshot.Clear();
        }

        protected override Color Tint(Color normal)
        {
            return Energised ? EnergisedColor : normal;
        }

        protected override void OnReset()
        {
            Energised = false;
            _cutThisActivation.Clear();
        }

        // A hidden (deactivated) tool cannot stay energised; a hold that spans a hide counts as two
        // activations.
        void OnDisable()
        {
            Energised = false;
            _cutThisActivation.Clear();
        }
    }
}
