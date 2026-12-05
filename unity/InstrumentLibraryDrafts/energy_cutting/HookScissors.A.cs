// HookScissors: laparoscopic hook scissors, single action. Real instrument: 5 mm rotating shaft,
// 33 cm working length, ring handle, 10 to 12.7 mm blades about 0.76 mm thick. One blade is fixed in
// line with the shaft; the other pivots on a clevis pin driven by a push rod. Each blade has a straight
// inner cutting edge that ends in a short, blunt hook pointing at the other blade, so a clipped duct,
// artery or suture tail held in the mouth cannot slide forward out of the blades while it is cut.
//
// Tasks: chole_cvs, Divide stage, right hand, in place of the straight scissors. Its cut:cystic_duct and
// cut:cystic_artery lines are what the scene turns into step_complete:divide_duct and
// step_complete:divide_artery (with the clip positions); this class never writes a step.
// Not recommended for fls_pattern_cut (short hooked bites snag gauze; use the straight scissors).
//
// Tool ID: scissors (Ids.Scissors), on the AGENTS.md 2.3 list, NOT proposed, no contract change.
// It is a swap-in variant of the scissors port: the hub refuses a second "scissors" registration and
// InstrumentRack keys instruments by ToolId, so the main session replaces the Registry Create lambda
// for scissors and never adds a second entry.
//
// Action input (LMB or Space on desktop, VR trigger via Press): toggle, like the straight scissors.
// Press 1 closes the moving (upper) blade and the cut is decided on that frame; press 2 reopens it and
// writes nothing. ActionHeld is unused.
//
// Events: cut:<structure_id> through InstrumentBase.LogCut only, on the frame of each open-to-closed
// press, once per structure ID per closing, in ordinal ID order, for every structure that is both in
// the base contact probe and inside the mouth (between the two cutting edges, see OnClosedOn). Written
// only while a task runs; a closing before task_start writes nothing and is not retried. Any ID can be
// cut (liver or gallbladder is a wrong-structure cut for the scorer). critical_contact:<id> is written
// by InstrumentBase, never here. Nothing on open; no drop, clip_placed or step_complete.
//
// Sources:
//   https://patents.google.com/patent/US5203785 (single moving blade, inner edge ending in a blunt hook)
//   https://www.laparoscopyhospital.com/v6.htm (hook scissors hold the structure while cutting; ducts, artery)
//   https://radiopaedia.org/articles/24818 (cystic duct about 2 to 3 mm wide)
//
// Training only, not for clinical use.

using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Single-action hook scissors (tool ID "scissors"). Jaw 1 = open, 0 = closed; only the upper blade
    /// moves. Pose rule as InstrumentBase: origin at the tip, local +Z from the port pivot toward the tip.
    ///
    /// Mouth model. Each blade stands on edge (thin in X, tall in Y) and the two are offset in X so they
    /// shear side by side. The fixed blade's cutting edge is its upper face (y = +CuttingEdge), the moving
    /// blade's is its lower face. At the press frame, with the current Jaw (a re-press mid-opening has a
    /// smaller mouth), the material that will be cut is the wedge between the two edges: from the point
    /// where the edges cross (they already overlap nearer the pin, as in real scissors) to the blade tips,
    /// which includes the throat between the hooks (the hooks trap what is there). Nothing below the fixed
    /// blade's edge, above the moving blade, or more than 0.9 mm beside the blade pair is in the mouth.
    ///
    /// A structure is cut when it is in the base 'between' list (InstrumentBase probe, kept identical to
    /// the straight scissors so critical_contact counts stay comparable) AND either
    ///  1. its surface crosses one of the boxes that tile the wedge (Physics.OverlapBoxNonAlloc), or
    ///  2. no surface crosses the wedge and the wedge centre is enclosed by it in the blade plane (a ray
    ///     from 8 mm away along +Y, -Y, +Z and -Z of the tool reaches its surface before the centre).
    /// Rule 2 exists because anatomy uses static non-convex MeshColliders, which are triangle surfaces:
    /// a duct wider than the local gap, squeezed in the mouth, contains the boxes and touches none.
    /// Collider.ClosestPoint is not used: it does not support non-convex MeshColliders.
    /// A tool buried deep inside the liver touches no surface and cuts nothing (base pitfall).
    ///
    /// Not simulated: partial closure to trap then cut, tenting, monopolar energy, partial ductotomy
    /// (no event exists for them). Anatomy is static and the tool has no colliders.
    /// </summary>
    public class HookScissors : TwoJawInstrument
    {
        // ---- working end, meters ----
        const float BladeLength = 0.012f;             // real 10 to 12.7 mm
        const float BladeThickness = 0.0008f;         // X; real about 0.76 mm
        const float BladeHeight = 0.0018f;            // Y; design value, no published figure found
        const float BladeOffsetX = 0.0004f;           // blades side by side, so they shear and do not z-fight
        const float CuttingEdge = BladeHeight * 0.5f; // inner edge, measured from the blade axis
        const float HookLength = 0.0008f;             // Z
        const float HookReach = 0.0012f;              // how far the hook stands past the cutting edge
        const float ClevisRadiusScale = 0.0045f;
        const float ClevisHalfLength = 0.00125f;

        // ---- mouth and cut rule ----
        const float MouthHalfWidth = 0.0009f;         // blade pair spans x = +-0.8 mm, plus 0.1 mm
        const float MouthMargin = 0.0003f;
        const float MinTipGap = 0.0003f;              // edges closer than this at the tips: nothing between
        const float EnclosureRay = 0.008f;
        const int EdgeSlabs = 4;                      // boxes along the moving edge; 2 more for the throat
        const float SoftCutMinGapS = 0.5f;            // chole-cvs-design.md section 4, liver and gallbladder

        public override string ToolId { get { return Ids.Scissors; } }
        public override string DisplayName { get { return "hook scissors"; } }
        public override string ActionHelp { get { return "LMB or Space: close/open hooked blades"; } }

        protected override float JawLength { get { return BladeLength; } }
        // Single action: all the opening comes from one blade, so about twice a double-action angle.
        // 30 deg gives 6 mm between blade axes at the tips (4.3 mm between the cutting edges).
        protected override float JawOpenAngle { get { return 30f; } }
        protected override float JawSpeed { get { return 6f; } } // about 0.17 s open to closed
        protected override bool BothJawsMove { get { return false; } }
        // InputMode (Toggle), ProbeCenter (0, 0, -4.8 mm) and ProbeRadius (4 mm) are inherited on purpose.

        /// <summary>
        /// Off by default (same behaviour as the straight scissors: one cut per structure per closing).
        /// On: the cut debounce of chole-cvs-design.md section 4, ducts and vessels are cut once until
        /// ResetTool, other tissue at most once per 0.5 s. The main B session decides.
        /// </summary>
        public bool DesignDocDebounce;

        /// <summary>cut lines written by the last closing (0 when no task runs).</summary>
        public int LastClosingCuts { get; private set; }

        readonly Collider[] _overlap = new Collider[32];
        readonly RaycastHit[] _rays = new RaycastHit[16];
        readonly float[] _slabZ = new float[EdgeSlabs + 3];
        readonly List<AnatomyStructure> _inMouth = new List<AnatomyStructure>();
        readonly List<AnatomyStructure> _candidates = new List<AnatomyStructure>();
        readonly List<int> _sides = new List<int>();
        readonly List<AnatomyStructure> _toCut = new List<AnatomyStructure>();
        readonly HashSet<string> _tubesCut = new HashSet<string>();
        readonly Dictionary<string, float> _softCutAt = new Dictionary<string, float>();

        // Mouth at the press frame, tool-local (y, z): edges cross at (CuttingEdge, _zCross); moving edge
        // tip at (_yTipUpper, _zTipUpper); fixed edge tip at (CuttingEdge, 0).
        float _zCross, _zTipUpper, _yTipUpper, _slope;
        Vector3 _mouthCentre;

        // ---- visuals ----

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            float x = upper ? BladeOffsetX : -BladeOffsetX;

            GameObject blade = MakeTipPart(PrimitiveType.Cube, upper ? "BladeUpper" : "BladeLower", hinge, color);
            blade.transform.localScale = new Vector3(BladeThickness, BladeHeight, BladeLength);
            blade.transform.localPosition = new Vector3(x, 0f, BladeLength * 0.5f);

            // Blunt hook at the distal end, standing past the cutting edge toward the other blade.
            float hookY = CuttingEdge + HookReach * 0.5f;
            GameObject hook = MakeTipPart(PrimitiveType.Cube, upper ? "HookUpper" : "HookLower", hinge, color);
            hook.transform.localScale = new Vector3(BladeThickness, HookReach, HookLength);
            hook.transform.localPosition = new Vector3(x, upper ? -hookY : hookY, BladeLength - HookLength * 0.5f);
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // Clevis: the fork at the end of the shaft that holds the pin; insulated, not tinted.
            Color dark = new Color(0.15f, 0.15f, 0.17f);
            GameObject clevis = MakePart(PrimitiveType.Cylinder, "Clevis", parent, dark);
            clevis.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            clevis.transform.localScale = new Vector3(ClevisRadiusScale, ClevisHalfLength, ClevisRadiusScale);
            clevis.transform.localPosition = new Vector3(0f, 0f, -BladeLength + ClevisHalfLength);

            // Pivot pin across the clevis (along X); its heads show on both sides.
            GameObject pin = MakePart(PrimitiveType.Cylinder, "PivotPin", parent, new Color(0.6f, 0.6f, 0.62f));
            pin.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            pin.transform.localScale = new Vector3(0.0010f, 0.0025f, 0.0010f);
            pin.transform.localPosition = new Vector3(0f, 0f, -BladeLength + 0.0006f);
        }

        // ---- cut ----

        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            LastClosingCuts = 0;
            if (!ComputeMouth()) return; // blades barely open: the cutting edges already overlap

            CollectMouthSurfaces();

            _toCut.Clear();
            _candidates.Clear();
            for (int i = 0; i < between.Count; i++)
            {
                AnatomyStructure s = between[i];
                if (s == null || string.IsNullOrEmpty(s.Id)) continue;
                if (_inMouth.Contains(s)) _toCut.Add(s);
                else _candidates.Add(s);
            }
            for (int i = 0; i < _inMouth.Count; i++)
            {
                if (!between.Contains(_inMouth[i]))
                    Debug.LogWarning("[" + ToolId + "] hook scissors: " + _inMouth[i].Id
                                     + " is in the mouth but outside the contact probe, not cut");
            }
            if (_candidates.Count > 0) AddEnclosedCandidates();

            SortById(_toCut); // PhysX hit order is not reproducible (AGENTS 2.6)

            float now = Time.unscaledTime;
            string previous = null;
            for (int i = 0; i < _toCut.Count; i++)
            {
                AnatomyStructure s = _toCut[i];
                if (s.Id == previous) continue; // one line per ID per closing, even for a split tube
                previous = s.Id;

                bool tube = s.Tissue == "duct" || s.Tissue == "vessel";
                if (DesignDocDebounce)
                {
                    float last;
                    if (tube && _tubesCut.Contains(s.Id)) continue;
                    if (!tube && _softCutAt.TryGetValue(s.Id, out last) && now - last < SoftCutMinGapS) continue;
                }
                // Marked only when the line was written, so a closing before task_start uses nothing up.
                if (!LogCut(s)) continue;
                LastClosingCuts++;
                if (DesignDocDebounce)
                {
                    if (tube) _tubesCut.Add(s.Id);
                    else _softCutAt[s.Id] = now;
                }
            }
        }

        protected override void ResetVariant()
        {
            LastClosingCuts = 0;
            _tubesCut.Clear();
            _softCutAt.Clear();
        }

        /// <summary>
        /// Wedge between the cutting edges for the current Jaw, tool-local. The moving edge, rotated by
        /// a about the pin at z = -L, runs through (y, z) = (-e cos a + d sin a, -L + e sin a + d cos a)
        /// for d along the blade; the fixed edge is y = e. False when the tips are less than MinTipGap apart.
        /// </summary>
        bool ComputeMouth()
        {
            float a = Jaw * JawOpenAngle * Mathf.Deg2Rad;
            float sin = Mathf.Sin(a), cos = Mathf.Cos(a);
            float len = JawLength;
            if (len * sin - CuttingEdge * (1f + cos) < MinTipGap) return false; // also guarantees sin > 0

            float dCross = CuttingEdge * (1f + cos) / sin; // < len, by the test above
            _slope = sin / cos;
            _zCross = -len + CuttingEdge * sin + dCross * cos;
            _zTipUpper = Mathf.Min(-len + CuttingEdge * sin + len * cos, 0f);
            _yTipUpper = CuttingEdge + (_zTipUpper - _zCross) * _slope;

            for (int i = 0; i <= EdgeSlabs; i++)
                _slabZ[i] = Mathf.Lerp(_zCross, _zTipUpper, i / (float)EdgeSlabs);
            _slabZ[EdgeSlabs + 1] = _zTipUpper * 0.5f; // throat, between the moving tip and the fixed tip
            _slabZ[EdgeSlabs + 2] = 0f;

            // Centroid of the wedge triangle: inside every tiling of it.
            _mouthCentre = new Vector3(0f, (2f * CuttingEdge + _yTipUpper) / 3f, (_zCross + _zTipUpper) / 3f);
            return true;
        }

        /// <summary>Top of the wedge at tool-local z: the moving edge, then the chord from its tip to the fixed tip.</summary>
        float TopAt(float z)
        {
            if (z <= _zTipUpper) return CuttingEdge + Mathf.Max(0f, z - _zCross) * _slope;
            float t = (z - _zTipUpper) / -_zTipUpper; // here _zTipUpper < z <= 0
            return Mathf.Lerp(_yTipUpper, CuttingEdge, t);
        }

        /// <summary>Structures whose surface crosses the wedge, tiled by boxes along z.</summary>
        void CollectMouthSurfaces()
        {
            _inMouth.Clear();
            Quaternion rot = transform.rotation;
            float bottom = CuttingEdge - MouthMargin;
            for (int k = 0; k < _slabZ.Length - 1; k++)
            {
                float z0 = _slabZ[k], z1 = _slabZ[k + 1];
                if (z1 - z0 < 1e-6f) continue;
                // The top rises along the moving edge and falls along the chord: its maximum over the
                // slab is at the moving tip when the tip lies inside the slab, else at the nearer end.
                float top = TopAt(Mathf.Clamp(_zTipUpper, z0, z1)) + MouthMargin;
                Vector3 centre = new Vector3(0f, (bottom + top) * 0.5f, (z0 + z1) * 0.5f);
                Vector3 half = new Vector3(MouthHalfWidth, (top - bottom) * 0.5f, (z1 - z0) * 0.5f + MouthMargin);
                int n = Physics.OverlapBoxNonAlloc(transform.TransformPoint(centre), half, _overlap, rot,
                                                   ~0, QueryTriggerInteraction.Ignore);
                if (n == _overlap.Length) Debug.LogWarning("[" + ToolId + "] hook scissors: mouth query buffer full");
                for (int i = 0; i < n; i++)
                {
                    Collider col = _overlap[i];
                    _overlap[i] = null;
                    if (col == null) continue;
                    AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
                    if (s == null || string.IsNullOrEmpty(s.Id) || _inMouth.Contains(s)) continue;
                    _inMouth.Add(s);
                }
            }
        }

        /// <summary>
        /// For probe structures whose surface does not cross the wedge: the wedge is then wholly inside or
        /// wholly outside each of them (the boxes form one connected region), so testing its centre decides.
        /// Inside = the structure's surface lies between the centre and a point 8 mm away in all four
        /// in-plane directions (front faces only, Physics.queriesHitBackfaces is left at its default).
        /// </summary>
        void AddEnclosedCandidates()
        {
            _sides.Clear();
            for (int i = 0; i < _candidates.Count; i++) _sides.Add(0);

            Vector3 centre = transform.TransformPoint(_mouthCentre);
            for (int k = 0; k < 4; k++)
            {
                Vector3 u = k == 0 ? transform.up : k == 1 ? -transform.up : k == 2 ? transform.forward : -transform.forward;
                int n = Physics.RaycastNonAlloc(centre + u * EnclosureRay, -u, _rays, EnclosureRay,
                                                ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    Collider col = _rays[i].collider;
                    if (col == null) continue;
                    AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
                    int idx = s != null ? _candidates.IndexOf(s) : -1;
                    if (idx >= 0) _sides[idx] |= 1 << k;
                }
            }
            for (int i = 0; i < _candidates.Count; i++)
                if (_sides[i] == 0xF) _toCut.Add(_candidates[i]);
        }

        /// <summary>Stable insertion sort by Id, ordinal; lists here hold a handful of structures.</summary>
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
