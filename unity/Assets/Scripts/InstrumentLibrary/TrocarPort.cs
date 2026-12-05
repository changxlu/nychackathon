// TrocarPort: visual and kinematics helper for a laparoscopic trocar port. Not an instrument.
//
// Real device: a trocar is an obturator inside a hollow cannula, with a seal housing (flap and
// duckbill valve) and a Luer insufflation stopcock on the outer end. After entry the obturator is
// withdrawn and the cannula stays in the abdominal wall as a passive port. Every instrument passes
// through it and pivots on it (remote centre of motion): 4 DOF, pitch and yaw about the pivot, roll
// about the shaft, insert/withdraw along it. Fulcrum effect: tangential hand motion is reversed at
// the tip and scaled by L_in / L_out; radial motion is 1:1. Perceived stiffness scales with the
// ratio squared and hand tremor with the ratio (Nisky 2012).
//
// Tasks and steps: every task (fls_peg_transfer, fls_pattern_cut, chole_cvs), one port per hand.
// It is scenery plus numbers and takes part in no step. Standard 4-port lap chole mapping:
// grasper_L through a 5 mm port (DiameterM 0.005, Hartmann's pouch for retract_gallbladder); the
// right-hand pivot that grasper_R, hook, scissors and clip_applier share through the rack swap uses
// a 10 mm port (DiameterM 0.010; the 10 mm clip applier needs it for clip_duct and clip_artery).
//
// Tool ID: none. Not an ITelemetryTool, not in InstrumentRack.Registry, no LibraryIds entry, so no
// contract change is needed.
// Action input: none. It never reads ActionHeld or Input; the action belongs to the instrument in
// the port.
// Events: none. No TelemetryHub calls, no colliders (each primitive's collider is disabled and
// destroyed at build), no physics. FulcrumRatio is for HUD and debrief only: it is not in
// Contract 2 and must not go into telemetry (C can recompute it from pose lines).
//
// Each LateUpdate (execution order 1000, after the rack and the tools):
//  1. Source: Instrument (TargetPosition and Pivot, written in Update); else Tip.position plus the
//     Pivot field (Pivot read from a Grasper on Tip when FollowGrasperPivot); else nothing. The
//     source's pivot is copied into Pivot. Never writes to Instrument or Tip.
//  2. Direction = unit(tip - pivot), kept from the last good frame when the tip sits on the pivot,
//     when the tool is hidden (swapped out) or when the input is not finite.
//  3. InsertionDepth, OutsideLength = max(0, ShaftLengthM - depth), FulcrumRatio = depth /
//     max(outside, 0.01). No visible tool: depth 0, outside ShaftLengthM, ratio 0.
//  4. ReachMarginM, AtHandleStop, TipInsideCannula, HandleEnd: report only, the tip is never moved.
//  5. Visual root at the pivot, local +Z = pivot to tip (same axis as InstrumentBase), so the
//     cannula stays coaxial with the drawn shaft.
//
// Numbers (meters): outer diameter drawn as nominal bore + 0.0033 (measured 5 mm ports average
// 8.3 mm OD, 12 mm ports 15.3 mm, Limperg 2024; about 13.3 mm for 10 mm is inferred). Standard
// cannula 0.10 long; standard instrument working length 0.33. Housing and stopcock sizes are
// estimates (no source). The InstrumentBase drawn shaft ends about 0.312 from the tip, 18 mm short
// of 0.33; that gap is expected and is not read from the instrument.
// Not modelled: abdominal wall compliance and pivot wander, seal drag, the port drifting with the
// instrument, the angular range limit of a deep port.
//
// Notes for the main B session:
// - Put this component on its own GameObject, never on a tool or a child of one: SetVisible(false)
//   deactivates the tool and would stop and hide the port (a warning is logged once).
// - One port per hand: each frame set Instrument = hand's held instrument (or null) and Tip = the
//   hand's grasper transform. Grasper is not an InstrumentBase, so graspers go through Tip; their
//   Pivot is then read automatically. A port bound to a single tool shows HasInstrument = false
//   while that tool is swapped out and stays drawn at its last pivot and direction, as a real port
//   stays in the wall.
// - InstrumentRack Inits every instrument with grasper_L's pivot and home. A port bound to an
//   instrument that no hand has equipped yet is therefore drawn at the LEFT pivot.
// - With no Instrument or Tip the cannula is hidden (it would sit at Pivot, (0,0,0) by default, the
//   board centre). For a static port with no instrument (camera or assistant port), set Pivot and
//   ShowWhenUnbound = true; it points along world +Z until a tool has been seen.
// - With 0.33 m instruments, a centred 0.10 m cannula and a 0.03 m housing the deepest real
//   insertion is about 0.25 m, but the board centre is about 0.255 m from each scene pivot: the
//   pivots sit about 3 cm too far for real reach (ReachMarginM, AtHandleStop show it).
// - Beyond about 0.262 m depth the drawn shaft ends inside the cannula and the instrument looks
//   swallowed by the port. Expected with this scene geometry, not a TrocarPort bug.
// - If the cannula crowds the camera view, set InsideLengthM to about 0.025 (also more realistic).
//
// Sources:
//   Limperg et al. 2024, Laparoscopic trocars: marketed versus true dimensions
//     https://read.qxmd.com/read/38242350/laparoscopic-trocars-marketed-versus-true-dimensions-a-descriptive-study
//   Nisky et al. 2012, Perception of stiffness in laparoscopy: the fulcrum effect
//     https://pmc.ncbi.nlm.nih.gov/articles/PMC4102265
//   StatPearls, Laparoscopic cholecystectomy (port placement)
//     https://www.ncbi.nlm.nih.gov/books/NBK448145/
//
// Training only, not for clinical use.

using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Draws a trocar cannula at an instrument's port pivot, coaxial with the shaft, and reports the
    /// fulcrum geometry. Source: Instrument (TargetPosition and Pivot), else Tip plus Pivot.
    /// Visual root "TrocarPort_&lt;name&gt;" lives at the scene root; local +Z = pivot to tip.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    public class TrocarPort : MonoBehaviour
    {
        /// <summary>Cannula wall: true OD is about nominal + 3.3 mm (measured 5 mm: 8.3 OD; 12 mm: 15.3 OD).</summary>
        public const float WallM = 0.0033f;
        /// <summary>Floor on the outside length in the ratio denominator (cap 33 for a 0.33 m shaft).</summary>
        public const float MinOutsideM = 0.01f;
        /// <summary>Tip closer to the pivot than this keeps the previous Direction.</summary>
        public const float MinDirM = 1e-4f;

        const float MaxDirM = 10f;                // farther than this is bad input, not a pose
        const float MinHousingDiameterM = 0.018f; // estimate, no source
        const float MinDrawnHousingM = 1e-4f;
        const float StopcockLengthM = 0.008f;     // estimate, no source
        const float StopcockSideM = 0.004f;
        const float WallRingDiameterM = 0.02f;
        const float WallRingThicknessM = 0.002f;
        const float VerticalDot = 0.999f;

        static readonly Quaternion AlongZ = Quaternion.Euler(90f, 0f, 0f); // cylinder Y axis onto +Z
        static readonly Color HousingColor = new Color(0.07f, 0.07f, 0.08f);
        static readonly Color StopcockColor = new Color(0.55f, 0.62f, 0.75f);
        static readonly Color WallRingColor = new Color(0.80f, 0.55f, 0.50f);

        [Header("Source: an instrument, or a tip transform plus a pivot")]
        public InstrumentBase Instrument;
        public Transform Tip;
        /// <summary>Port pivot, world meters. Overwritten from Instrument (or a Grasper on Tip) each frame.</summary>
        [Tooltip("Port pivot, world meters. Overwritten from Instrument, or from a Grasper on Tip.")]
        public Vector3 Pivot;
        [Tooltip("In Tip mode, read the pivot from a Grasper on the Tip transform each frame.")]
        public bool FollowGrasperPivot = true;
        [Tooltip("Draw the cannula at Pivot even when neither Instrument nor Tip is set.")]
        public bool ShowWhenUnbound = false;

        [Header("Port (meters)")]
        [Tooltip("Nominal bore: 0.005 for a 5 mm port, 0.010 for a 10 mm port.")]
        public float DiameterM = 0.005f;
        [Tooltip("Cannula length: 0.055-0.070 short, 0.10 standard, 0.15 long.")]
        public float LengthM = 0.10f;
        [Tooltip("Cannula length inside the pivot (into the body). Realistic 0.02-0.03.")]
        public float InsideLengthM = 0.05f;
        [Tooltip("Instrument working length: 0.33 standard, 0.25 short, 0.43-0.45 bariatric.")]
        public float ShaftLengthM = 0.33f;
        [Tooltip("Seal housing height on the outer end (estimate).")]
        public float HousingLengthM = 0.03f;

        [Header("Visual")]
        public bool DrawHousing = true;
        public bool DrawStopcock = true;
        public bool DrawWallRing = false;
        public Color CannulaColor = new Color(0.22f, 0.22f, 0.24f);

        // ---- read-only results, current after this component's LateUpdate (or Refresh) ----
        /// <summary>Pivot to tip, meters (0 when no instrument is in the port).</summary>
        public float InsertionDepth { get; private set; }
        /// <summary>Shaft length outside the pivot: ShaftLengthM - depth, clamped at 0.</summary>
        public float OutsideLength { get; private set; }
        /// <summary>Inside over outside length: tangential tip/hand scale (reversed), and tremor gain.</summary>
        public float FulcrumRatio { get; private set; }
        /// <summary>Insertion left before a real handle meets the housing; negative = beyond real reach.</summary>
        public float ReachMarginM { get; private set; }
        public bool HasInstrument { get; private set; }
        /// <summary>The tip has not come out of the cannula's inner end yet.</summary>
        public bool TipInsideCannula { get; private set; }
        /// <summary>A real instrument of ShaftLengthM could not reach this deep through this port.</summary>
        public bool AtHandleStop { get; private set; }
        /// <summary>Where the handle end of a real shaft would be, world meters.</summary>
        public Vector3 HandleEnd { get; private set; }

        /// <summary>Unit vector from the pivot toward the tip (into the body).</summary>
        public Vector3 Direction { get { return _direction; } }
        /// <summary>Drawn outer diameter: nominal bore plus the measured wall.</summary>
        public float OuterDiameterM { get { return DiameterM + WallM; } }
        /// <summary>Deepest insertion a real shaft allows: shaft - cannula outside the pivot - housing.</summary>
        public float MaxInsertionM { get { return ShaftLengthM - (LengthM - InsideLengthM) - HousingLengthM; } }
        /// <summary>Stiffness felt at the hand relative to the tissue's: ratio squared (Nisky 2012). Informational.</summary>
        public float PerceivedStiffnessScale { get { return FulcrumRatio * FulcrumRatio; } }
        /// <summary>The scene-root object holding the primitives (null before the first OnEnable).</summary>
        public GameObject VisualRoot { get { return _root; } }

        Vector3 _direction = Vector3.forward;
        bool _haveDirection;
        Vector3 _lastGoodPivot;
        GameObject _root;
        Transform _cannula, _housing, _stopcock, _wallRing;
        readonly Material[] _materials = new Material[4];
        Color _appliedColor;
        Transform _grasperTip;     // Tip that _grasper was looked up for
        Grasper _grasper;
        Object _checkedBinding;    // source the placement warning was last checked for
        bool _warned;

        // ---- pure helpers ----

        /// <summary>
        /// Fulcrum ratio of a rigid shaft through a fixed pivot: depth = |tip - pivot|,
        /// outside = max(0, shaft - depth), ratio = depth / max(outside, 0.01).
        /// </summary>
        public static float FulcrumRatioFor(Vector3 pivot, Vector3 tip, float shaftLengthM, out float depth, out float outside)
        {
            depth = (tip - pivot).magnitude;
            outside = Mathf.Max(0f, shaftLengthM - depth);
            return depth / Mathf.Max(outside, MinOutsideM);
        }

        /// <summary>
        /// Handle end of a rigid shaft whose tip is at tip and which passes through pivot:
        /// pivot - dir * max(0, shaft - depth). Returns pivot when tip and pivot coincide.
        /// </summary>
        public static Vector3 HandleFromTip(Vector3 pivot, Vector3 tip, float shaftLengthM)
        {
            Vector3 v = tip - pivot;
            float d = v.magnitude;
            if (d < MinDirM) return pivot;
            return pivot - (v / d) * Mathf.Max(0f, shaftLengthM - d);
        }

        /// <summary>
        /// Remote-centre kinematics for a future VR handle mapping: the tip of a rigid shaft of
        /// shaftLengthM whose handle end is at handle and which passes through pivot. Sideways hand
        /// motion comes out reversed and scaled by inside/outside at the tip; motion along the shaft
        /// is 1:1. If the handle is farther than shaftLengthM from the pivot the tip is still outside
        /// the body. Returns pivot when the handle sits on the pivot (direction undefined).
        /// </summary>
        public static Vector3 TipFromHandle(Vector3 pivot, Vector3 handle, float shaftLengthM)
        {
            Vector3 v = pivot - handle;
            float outside = v.magnitude;
            if (outside < MinDirM) return pivot;
            return handle + (v / outside) * shaftLengthM;
        }

        // ---- lifecycle ----

        void OnEnable()
        {
            _grasperTip = null; // look the Grasper up again (it may have been added since)
            _grasper = null;
            Refresh();
        }

        void OnDisable()
        {
            if (_root != null) _root.SetActive(false);
        }

        void OnDestroy()
        {
            if (_root != null) Destroy(_root);
            _root = null;
            for (int i = 0; i < _materials.Length; i++)
            {
                if (_materials[i] != null) Destroy(_materials[i]);
                _materials[i] = null;
            }
        }

        void OnValidate()
        {
            Sanitize();
        }

        void LateUpdate()
        {
            Refresh();
        }

        /// <summary>Recomputes the numbers and places the cannula now (e.g. right after binding a source).</summary>
        public void Refresh()
        {
            Sanitize(); // values set from code get the same limits as Inspector edits
            EnsureBuilt();
            CheckBinding();

            // (1) Source. Never writes to Instrument or Tip.
            Vector3 tip = Pivot;
            bool has = false;
            bool bound = false;
            if (Instrument != null)
            {
                // Both written in Update by the rack, so LateUpdate order does not matter.
                bound = true;
                tip = Instrument.TargetPosition;
                if (Finite(Instrument.Pivot)) Pivot = Instrument.Pivot;
                has = Instrument.isActiveAndEnabled && Instrument.Visible;
            }
            else if (Tip != null)
            {
                bound = true;
                tip = Tip.position; // where the tool is drawn, so the cannula matches the drawn shaft
                has = Tip.gameObject.activeInHierarchy;
                Grasper g = GrasperOnTip();
                if (g != null && FollowGrasperPivot && Finite(g.Pivot)) Pivot = g.Pivot;
            }

            if (Finite(Pivot)) _lastGoodPivot = Pivot;
            else { Pivot = _lastGoodPivot; has = false; }
            Vector3 p = Pivot;

            // (2) Direction. NaN or infinity fails d < MaxDirM, so bad input counts as no tool.
            Vector3 v = tip - p;
            float d = v.magnitude;
            bool sane = d < MaxDirM;
            if (!sane) has = false;
            // A hidden tool never moves the port, except once at start so the port does not first
            // point along world +Z when its tool starts hidden.
            if (sane && d >= MinDirM && (has || (bound && !_haveDirection)))
            {
                _direction = v / d;
                _haveDirection = true;
            }

            // (3) Fulcrum metrics.
            if (has)
            {
                float depth, outside;
                FulcrumRatio = FulcrumRatioFor(p, tip, ShaftLengthM, out depth, out outside);
                InsertionDepth = depth;
                OutsideLength = outside;
            }
            else
            {
                FulcrumRatio = 0f;
                InsertionDepth = 0f;
                OutsideLength = ShaftLengthM;
            }
            HasInstrument = has;

            // (4) Extras, report only.
            TipInsideCannula = has && InsertionDepth < InsideLengthM;
            HandleEnd = p - _direction * OutsideLength;
            ReachMarginM = MaxInsertionM - InsertionDepth;
            AtHandleStop = has && ReachMarginM <= 0f;

            // (5) Visual root at the pivot, local +Z = pivot to tip.
            bool show = enabled && gameObject.activeInHierarchy && (bound || ShowWhenUnbound);
            if (_root.activeSelf != show) _root.SetActive(show);
            if (!show) return;
            Vector3 up = Mathf.Abs(Vector3.Dot(_direction, Vector3.up)) > VerticalDot ? Vector3.forward : Vector3.up;
            _root.transform.SetPositionAndRotation(p, Quaternion.LookRotation(_direction, up));
            LayoutParts();
        }

        // ---- source ----

        Grasper GrasperOnTip()
        {
            if (!ReferenceEquals(Tip, _grasperTip))
            {
                _grasperTip = Tip;
                _grasper = Tip != null ? Tip.GetComponent<Grasper>() : null;
            }
            return _grasper;
        }

        /// <summary>Warns once if this component would be hidden together with the tool it tracks.</summary>
        void CheckBinding()
        {
            if (_warned) return;
            Object binding = Instrument != null ? (Object)Instrument : Tip;
            if (ReferenceEquals(binding, _checkedBinding)) return;
            _checkedBinding = binding;
            Transform tool = Instrument != null ? Instrument.transform : Tip;
            if (tool == null || !transform.IsChildOf(tool)) return;
            _warned = true;
            Debug.LogWarning("[TrocarPort] " + name + " sits on (or under) the tool it tracks; hiding that tool "
                + "stops and hides the port. Put TrocarPort on its own GameObject.");
        }

        // ---- visual ----

        void EnsureBuilt()
        {
            if (_root != null) return; // also rebuilds if a scene change destroyed the root
            _root = new GameObject("TrocarPort_" + name); // scene root: clear of the tool's scale and SetVisual
            _root.SetActive(false);
            Transform rt = _root.transform;

            _cannula = MakePart(PrimitiveType.Cylinder, "Cannula", rt, CannulaColor, 0);
            _cannula.localRotation = AlongZ;
            _appliedColor = CannulaColor;

            _housing = MakePart(PrimitiveType.Cylinder, "Housing", rt, HousingColor, 1);
            _housing.localRotation = AlongZ;

            _stopcock = MakePart(PrimitiveType.Cube, "Stopcock", rt, StopcockColor, 2);

            _wallRing = MakePart(PrimitiveType.Cylinder, "WallRing", rt, WallRingColor, 3);
            _wallRing.localRotation = AlongZ; // flat faces across the shaft axis

            LayoutParts();
        }

        Transform MakePart(PrimitiveType type, string partName, Transform parent, Color color, int slot)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = partName;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false; // out of physics queries now; Destroy only lands at frame end
                Destroy(col);
            }
            go.transform.SetParent(parent, false);
            Material m = go.GetComponent<Renderer>().material; // per-part instance, destroyed in OnDestroy
            m.color = color;
            if (_materials[slot] != null) Destroy(_materials[slot]);
            _materials[slot] = m;
            return go.transform;
        }

        // Rescaled every frame so Inspector edits show live. Cylinder primitive: 1 across, 2 tall on Y.
        void LayoutParts()
        {
            float od = OuterDiameterM;
            float outsideCannula = LengthM - InsideLengthM; // cannula on the handle side of the pivot

            // Cannula: local z from -outsideCannula to +InsideLengthM.
            _cannula.localScale = new Vector3(od, LengthM * 0.5f, od);
            _cannula.localPosition = new Vector3(0f, 0f, InsideLengthM - LengthM * 0.5f);
            if (CannulaColor != _appliedColor && _materials[0] != null)
            {
                _materials[0].color = CannulaColor;
                _appliedColor = CannulaColor;
            }

            bool housing = DrawHousing && HousingLengthM > MinDrawnHousingM;
            SetShown(_housing, housing);
            float dh = Mathf.Max(MinHousingDiameterM, 2f * od);
            float zh = -outsideCannula - HousingLengthM * 0.5f;
            if (housing)
            {
                _housing.localScale = new Vector3(dh, HousingLengthM * 0.5f, dh);
                _housing.localPosition = new Vector3(0f, 0f, zh);
            }

            bool stopcock = housing && DrawStopcock;
            SetShown(_stopcock, stopcock);
            if (stopcock)
            {
                // Luer side port on the housing, along local +X, overlapping the housing by 1 mm.
                _stopcock.localScale = new Vector3(StopcockLengthM, StopcockSideM, StopcockSideM);
                _stopcock.localPosition = new Vector3(dh * 0.5f + StopcockLengthM * 0.5f - 0.001f, 0f, zh);
            }

            SetShown(_wallRing, DrawWallRing);
            if (DrawWallRing)
            {
                float ring = Mathf.Max(WallRingDiameterM, od + 0.006f);
                _wallRing.localScale = new Vector3(ring, WallRingThicknessM * 0.5f, ring);
                _wallRing.localPosition = Vector3.zero;
            }
        }

        // ---- small helpers ----

        static void SetShown(Transform t, bool shown)
        {
            if (t != null && t.gameObject.activeSelf != shown) t.gameObject.SetActive(shown);
        }

        static bool Finite(Vector3 v)
        {
            return !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z)
                && !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);
        }

        static float Clamp(float v, float lo, float hi, float fallback)
        {
            return float.IsNaN(v) ? fallback : Mathf.Clamp(v, lo, hi);
        }

        void Sanitize()
        {
            DiameterM = Clamp(DiameterM, 0.003f, 0.015f, 0.005f);
            LengthM = Clamp(LengthM, 0.05f, 0.15f, 0.10f);
            InsideLengthM = Clamp(InsideLengthM, 0f, LengthM, LengthM * 0.5f);
            ShaftLengthM = Clamp(ShaftLengthM, 0.20f, 0.50f, 0.33f);
            HousingLengthM = Clamp(HousingLengthM, 0f, 0.06f, 0.03f);
        }
    }
}
