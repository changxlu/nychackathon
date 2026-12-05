// HookScissors: laparoscopic single-action hook scissors.
//
// Real instrument: 5 mm x 33 cm laparoscopic hook scissors. One blade is fixed in line with the shaft;
// the other pivots on a clevis pin. Each blade has a straight inner cutting edge that ends in a short,
// blunt transverse hook pointing at the opposite blade, so a duct, artery or suture tail is held in the
// mouth and cut in one bite instead of being squeezed out. Blades about 10-12.7 mm long.
//
// Tasks and steps: chole_cvs, Divide stage (right hand, in place of the straight scissors). Cutting
// cystic_duct / cystic_artery lets the scene emit step_complete:divide_duct / divide_artery (the scene
// decides that from InstrumentBase.CutMade and clip positions, not this class). Not recommended for
// fls_pattern_cut (short hooked bites snag gauze; use the straight Scissors there).
//
// Tool ID: "scissors" (Ids.Scissors), an existing contract ID, not proposed. It is a swap-in variant of
// Scissors: only one "scissors" can exist per session (TelemetryHub.RegisterTool refuses a duplicate and
// InstrumentRack keys instruments by ToolId), so it replaces the Scissors Create lambda in the registry.
//
// Action input (LMB or Space; VR trigger calls Press): toggle. Press 1 closes the upper blade, press 2
// reopens it. Only the upper blade moves (Jaw 1 open, 0 closed, about 0.17 s per travel).
//
// Events written by this class: cut:<structure_id>, only on the frame of an open-to-closed press, once per
// structure that is both in the base contact probe and inside the mouth between the blades, sorted by ID.
// Written only while a task runs (LogCut); a closing before task_start writes nothing and is not retried.
// Nothing is written on open. critical_contact:<id> comes from InstrumentBase, never from here.
// Pose lines (hub, 30 Hz): jaw = upper blade opening, contact from the inherited base probe, force null.
//
// Sources:
//   https://patents.google.com/patent/US5203785  (hook scissors blade and hook geometry, single action)
//   https://www.laparoscopyhospital.com/v6.htm    (hook scissors use: ducts, arteries, trap before cut)
//   https://radiopaedia.org/articles/24818        (cystic duct size, sizes the mouth opening)
//
// Training only, not for clinical use.

using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Single-action hook scissors (tool ID "scissors"). Toggle input; closing cuts every structure that is
    /// both under the base contact probe and inside the mouth box between the fixed and moving blades,
    /// once per closing, in ordinal ID order. No colliders, no rigidbody, no per-frame allocation.
    /// </summary>
    public class HookScissors : TwoJawInstrument
    {
        // Mouth filter (meters, local space of the tip).
        const float MinTipGap = 0.0003f;      // blades closer than this at the tip: nothing between them
        const float MouthHalfWidth = 0.0009f; // blade plane +/- 0.9 mm (the two blades side by side)
        const float MouthMargin = 0.0003f;

        // Visual sizes (meters).
        const float BladeThickness = 0.0008f;
        const float BladeHeight = 0.0018f;
        const float BladeXOffset = 0.0004f;   // blades shear side by side and never z-fight
        const float HookHeight = 0.0012f;     // protrusion past the cutting edge toward the other blade
        const float HookLength = 0.0008f;
        const float ClevisDiameter = 0.0045f;
        const float ClevisLength = 0.0025f;

        static readonly Color ClevisColor = new Color(0.15f, 0.15f, 0.17f);
        static readonly Color PinColor = new Color(0.55f, 0.56f, 0.58f);
        static readonly System.Comparison<AnatomyStructure> ById = (a, b) => string.CompareOrdinal(a.Id, b.Id);

        public override string ToolId { get { return Ids.Scissors; } }
        public override string DisplayName { get { return "hook scissors"; } }
        public override string ActionHelp { get { return "LMB or Space: close/open hooked blades"; } }

        protected override float JawLength { get { return 0.012f; } }
        // Single action: all the opening comes from one blade. 30 deg gives a 6 mm tip gap for a 4 mm duct.
        protected override float JawOpenAngle { get { return 30f; } }
        protected override float JawSpeed { get { return 6f; } }
        protected override JawInput InputMode { get { return JawInput.Toggle; } }
        protected override bool BothJawsMove { get { return false; } }
        // ProbeCenter / ProbeRadius are inherited on purpose ((0,0,-0.0048), r 0.004): critical_contact
        // counts stay identical to the straight scissors, so scores remain comparable.

        readonly Collider[] _boxHits = new Collider[32];
        readonly List<AnatomyStructure> _inMouth = new List<AnatomyStructure>();
        readonly List<AnatomyStructure> _toCut = new List<AnatomyStructure>();

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            float x = upper ? BladeXOffset : -BladeXOffset;

            // Blade on edge: thin in X, tall in Y, from the hinge to the tip.
            GameObject blade = MakeTipPart(PrimitiveType.Cube, upper ? "BladeUpper" : "BladeLower", hinge, color);
            blade.transform.localScale = new Vector3(BladeThickness, BladeHeight, JawLength);
            blade.transform.localPosition = new Vector3(x, 0f, JawLength * 0.5f);

            // Blunt distal hook pointing at the opposite blade (upper hook -Y, lower hook +Y).
            float y = (BladeHeight + HookHeight) * 0.5f * (upper ? -1f : 1f);
            GameObject hook = MakeTipPart(PrimitiveType.Cube, upper ? "HookUpper" : "HookLower", hinge, color);
            hook.transform.localScale = new Vector3(BladeThickness, HookHeight, HookLength);
            hook.transform.localPosition = new Vector3(x, y, JawLength - HookLength * 0.5f);
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // Clevis where the blades leave the shaft; not tinted, like Hook's insulated collar.
            GameObject clevis = MakePart(PrimitiveType.Cylinder, "Clevis", parent, ClevisColor);
            clevis.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            clevis.transform.localScale = new Vector3(ClevisDiameter, ClevisLength * 0.5f, ClevisDiameter);
            clevis.transform.localPosition = new Vector3(0f, 0f, -JawLength + ClevisLength * 0.5f);

            // Pivot pin across the clevis (along X), ends just visible on both sides.
            GameObject pin = MakePart(PrimitiveType.Cylinder, "PivotPin", parent, PinColor);
            pin.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            pin.transform.localScale = new Vector3(0.0010f, ClevisDiameter * 0.5f + 0.0002f, 0.0010f);
            pin.transform.localPosition = new Vector3(0f, 0f, -JawLength + 0.0005f);
        }

        /// <summary>Once per open-to-closed press, after the base refreshed contacts at this frame's pose.</summary>
        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            _toCut.Clear();
            Vector3 centre, halfExtents;
            if (!MouthBox(out centre, out halfExtents)) return; // re-pressed while nearly closed: empty mouth

            CollectMouth(centre, halfExtents);
            if (between != null)
                for (int i = 0; i < between.Count; i++)
                {
                    AnatomyStructure s = between[i];
                    if (s != null && _inMouth.Contains(s)) _toCut.Add(s);
                }

            // Diagnostic only: the probe sphere misses the mouth's far upper-tip corner; this is accepted.
            for (int i = 0; i < _inMouth.Count; i++)
                if (between == null || !between.Contains(_inMouth[i]))
                    Debug.LogWarning("[" + ToolId + "] hook scissors: " + _inMouth[i].Id
                                     + " is in the blade mouth but outside the contact probe; not cut");

            // Touching comes from PhysX hit order; sort so the event order is reproducible (AGENTS 2.6).
            if (_toCut.Count > 1) _toCut.Sort(ById);
            for (int i = 0; i < _toCut.Count; i++) LogCut(_toCut[i]);
            _toCut.Clear();
            _inMouth.Clear();
        }

        /// <summary>
        /// Local box between the fixed blade (y = 0) and the moving blade at the current Jaw value.
        /// False when the tip gap is too small to hold anything.
        /// </summary>
        bool MouthBox(out Vector3 centre, out Vector3 halfExtents)
        {
            float hTip = JawLength * Mathf.Sin(Jaw * JawOpenAngle * Mathf.Deg2Rad);
            centre = new Vector3(0f, hTip * 0.5f, -JawLength * 0.5f + MouthMargin);
            halfExtents = new Vector3(MouthHalfWidth, hTip * 0.5f + MouthMargin, JawLength * 0.5f + MouthMargin);
            return hTip >= MinTipGap;
        }

        /// <summary>Structures whose colliders overlap the mouth box, unique, into _inMouth.</summary>
        void CollectMouth(Vector3 centre, Vector3 halfExtents)
        {
            _inMouth.Clear();
            // The root is unscaled (like the base probe), so half extents are world meters.
            int n = Physics.OverlapBoxNonAlloc(transform.TransformPoint(centre), halfExtents, _boxHits,
                                               transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider col = _boxHits[i];
                _boxHits[i] = null;
                if (col == null) continue;
                AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
                if (s == null || string.IsNullOrEmpty(s.Id) || _inMouth.Contains(s)) continue;
                _inMouth.Add(s);
            }
        }

        protected override void ResetVariant()
        {
            _toCut.Clear();
            _inMouth.Clear();
        }

        // Editor aid for Play-mode checks: the mouth box that decides cuts at the current Jaw.
        void OnDrawGizmosSelected()
        {
            if (!Built) return;
            Vector3 centre, halfExtents;
            if (!MouthBox(out centre, out halfExtents)) return;
            Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
            Gizmos.color = new Color(1f, 0.5f, 0f, 0.8f);
            Gizmos.DrawWireCube(centre, halfExtents * 2f);
        }
    }
}
