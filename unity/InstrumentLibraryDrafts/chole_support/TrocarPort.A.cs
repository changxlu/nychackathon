// TrocarPort: visual and kinematics helper for a laparoscopic trocar port.
//
// Real device: a trocar is an obturator inside a hollow cannula with a seal housing and an
// insufflation stopcock on the outer end. After entry the obturator is withdrawn and the cannula
// stays in the abdominal wall as a passive port. Every instrument passes through it and pivots on
// it (remote centre of motion): 4 DOF, pitch and yaw about the pivot, roll about the shaft, and
// insert/withdraw along it. Fulcrum effect: tangential hand motion is reversed at the tip and scaled
// by L_in / L_out; radial motion is 1:1. Perceived stiffness scales with the ratio squared and hand
// tremor with the ratio (Nisky 2012).
//
// Tasks and steps: every task (fls_peg_transfer, fls_pattern_cut, chole_cvs), one port per hand.
// Standard 4-port lap chole mapping: grasper_L through a 5 mm port (DiameterM 0.005, used for
// retract_gallbladder); the right-hand pivot that grasper_R, hook, scissors and clip_applier share
// through the rack swap uses a 10 mm port (DiameterM 0.010; the 10 mm clip applier needs it for
// clip_duct and clip_artery).
//
// Tool ID: none. This is not an instrument: not an ITelemetryTool, not in InstrumentRack.Registry,
// no proposed ID, no contract change needed.
// Action input: none. It never reads ActionHeld or Input; the action belongs to the instrument
// passing through the port.
// Events: none. No telemetry, no TelemetryHub calls, no colliders, no physics. FulcrumRatio is
// informational only and is not in Contract 2 (C can recompute it from pose lines).
//
// What is modelled: the remote-centre geometry (insertion depth, outside length, fulcrum ratio,
// handle position, handle stop against the housing, tip still inside the cannula), plus pure static
// kinematics helpers (HandleFromTip, TipFromHandle) for a future VR handle mapping.
// Not modelled: abdominal wall compliance and pivot wander, seal drag, the port drifting with the
// instrument, angular range limits of a deep port. Reported values never move the tip.
//
// Notes for the main B session:
// - Bind Instrument (or Tip) to whatever the hand holds each frame; a port bound to a swapped-out
//   tool keeps drawing at its last pivot and direction and reports HasInstrument = false.
//   Grasper is not an InstrumentBase: use Tip mode (Tip = the grasper's transform); its Pivot is
//   then read from the Grasper automatically (FollowGrasperPivot).
// - With 0.33 m instruments, a centred 0.10 m cannula and a 0.03 m housing, the deepest real
//   insertion is about 0.25 m, but the board centre is about 0.255 m from each scene pivot: the
//   pivots sit about 3 cm too far for real reach (see ReachMarginM, AtHandleStop).
// - Beyond about 0.262 m depth the drawn shaft (about 0.312 m long) ends inside the cannula and the
//   instrument looks swallowed by the port. Expected with this scene geometry.
// - If the cannula crowds the camera view, set InsideLengthM to about 0.025 (also more realistic).
// - Do not add this component to the instrument's own GameObject (or a child of it): hiding the
//   tool would disable it. Put it on its own GameObject.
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

        const float MinHousingDiameterM = 0.018f; // estimate, no source
        const float StopcockLengthM = 0.008f;     // estimate, no source
        const float StopcockSideM = 0.004f;
        const float WallRingDiameterM = 0.02f;
        const float WallRingThicknessM = 0.002f;
        const float VerticalDot = 0.999f;

        static readonly Quaternion AlongZ = Quaternion.Euler(90f, 0f, 0f); // cylinder Y axis onto +Z

        [Header("Source: an instrument, or a tip transform plus a pivot")]
        public InstrumentBase Instrument;
        public Transform Tip;
        /// <summary>Port pivot, world meters. Written from the source while it is in the port.</summary>
        public Vector3 Pivot;
        [Tooltip("In Tip mode, read the pivot from a Grasper on the Tip transform each frame.")]
        public bool FollowGrasperPivot = true;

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

        // ---- read-only results, updated every LateUpdate ----
        /// <summary>Pivot to tip, meters (0 when no instrument is in the port).</summary>
        public float InsertionDepth { get; private set; }
        /// <summary>Shaft length outside the pivot: ShaftLengthM - depth, clamped at 0.</summary>
        public float OutsideLength { get; private set; }
        /// <summary>Inside over outside length: tangential tip/hand scale (reversed), and tremor gain.</summary>
        public float FulcrumRatio { get; private set; }
        /// <summary>Deepest real insertion left before the handle hits the housing; negative = beyond reach.</summary>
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
        /// <summary>Stiffness felt at the hand relative to the tissue's: ratio squared (Nisky 2012).</summary>
        public float PerceivedStiffnessScale { get { return FulcrumRatio * FulcrumRatio; } }

        Vector3 _direction = Vector3.forward;
        GameObject _root;
        Transform _cannula, _housing, _stopcock, _wallRing;
        readonly Material[] _materials = new Material[4];
        Color _appliedColor;
        bool _placed;
        bool _pivotFromSource; // the source's pivot was copied while it was in the port
        bool _warned;
        Transform _grasperTip; // Tip that _grasper was looked up for
        Grasper _grasper;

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
        /// Exact remote-centre kinematics: the tip of a rigid shaft of shaftLengthM whose handle end
        /// is at handle and which passes through pivot. Sideways hand motion comes out reversed and
        /// scaled by inside/outside at the tip; motion along the shaft is 1:1. Returns pivot when the
        /// handle sits on the pivot (direction undefined).
        /// </summary>
        public static Vector3 TipFromHandle(Vector3 pivot, Vector3 handle, float shaftLengthM)
        {
            Vector3 v = pivot - handle;
            float outside = v.magnitude;
            if (outside < MinDirM) return pivot;
            return handle + (v / outside) * shaftLengthM;
        }

        void Awake()
        {
            OutsideLength = ShaftLengthM;
            ReachMarginM = MaxInsertionM;
            HandleEnd = Pivot - _direction * ShaftLengthM;
        }

        void OnEnable()
        {
            EnsureBuilt();
            _root.SetActive(_placed); // first shown after the first placement, so it never flashes at the origin
            _grasperTip = Tip;
            _grasper = Tip != null ? Tip.GetComponent<Grasper>() : null;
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
            ClampSettings();
        }

        void ClampSettings()
        {
            DiameterM = Mathf.Clamp(DiameterM, 0.003f, 0.015f);
            LengthM = Mathf.Clamp(LengthM, 0.05f, 0.15f);
            InsideLengthM = Mathf.Clamp(InsideLengthM, 0f, LengthM);
            ShaftLengthM = Mathf.Clamp(ShaftLengthM, 0.20f, 0.50f);
            HousingLengthM = Mathf.Clamp(HousingLengthM, 0f, 0.06f);
        }

        void LateUpdate()
        {
            ClampSettings(); // values set from code get the same limits as Inspector edits
            EnsureBuilt();
            WarnIfOnTool();

            // (1) Source. Never writes to Instrument or Tip.
            Vector3 tip = Vector3.zero;
            Vector3 pivot = Pivot;
            bool has = false;
            bool sourcePivot = false;
            if (Instrument != null)
            {
                // Both written in Update by the rack, so LateUpdate order does not matter.
                tip = Instrument.TargetPosition;
                pivot = Instrument.Pivot;
                sourcePivot = true;
                has = Instrument.isActiveAndEnabled && Instrument.Visible;
            }
            else if (Tip != null)
            {
                tip = Tip.position;
                has = Tip.gameObject.activeInHierarchy;
                Grasper g = GrasperOnTip();
                if (g != null && FollowGrasperPivot)
                {
                    pivot = g.Pivot;
                    sourcePivot = true;
                }
            }

            // A real port stays in the wall when its instrument is withdrawn: keep the last pivot.
            if (sourcePivot && (has || !_pivotFromSource))
            {
                Pivot = pivot;
                if (has) _pivotFromSource = true;
            }
            Vector3 p = Pivot;

            // (2) Direction, kept while the port is empty or the tip sits on the pivot.
            Vector3 dir = tip - p;
            float d = dir.magnitude;
            if (has && d >= MinDirM) _direction = dir / d;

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

            // (5) Visual root at the pivot, local +Z = pivot to tip (same axis as InstrumentBase).
            Vector3 up = Mathf.Abs(Vector3.Dot(_direction, Vector3.up)) > VerticalDot ? Vector3.forward : Vector3.up;
            _root.transform.SetPositionAndRotation(p, Quaternion.LookRotation(_direction, up));
            LayoutParts();
            _placed = true;
            if (!_root.activeSelf) _root.SetActive(true);
        }

        Grasper GrasperOnTip()
        {
            if (!ReferenceEquals(Tip, _grasperTip))
            {
                _grasperTip = Tip;
                _grasper = Tip != null ? Tip.GetComponent<Grasper>() : null;
            }
            return _grasper;
        }

        void WarnIfOnTool()
        {
            if (_warned) return;
            Transform tool = Instrument != null ? Instrument.transform : Tip;
            if (tool == null || !transform.IsChildOf(tool)) return;
            _warned = true;
            Debug.LogWarning("[TrocarPort] " + name + " is on the tool it tracks; hiding the tool will hide the port. "
                + "Put TrocarPort on its own GameObject.");
        }

        // ---- visual ----

        void EnsureBuilt()
        {
            if (_root != null) return; // also rebuilds if a scene change destroyed the root
            _placed = false;
            _root = new GameObject("TrocarPort_" + name); // scene root: clear of the tool's scale and SetVisual
            _root.SetActive(false);
            Transform rt = _root.transform;

            _cannula = MakePart(PrimitiveType.Cylinder, "Cannula", rt, CannulaColor, 0);
            _cannula.localRotation = AlongZ;
            _appliedColor = CannulaColor;

            _housing = MakePart(PrimitiveType.Cylinder, "Housing", rt, new Color(0.07f, 0.07f, 0.08f), 1);
            _housing.localRotation = AlongZ;

            _stopcock = MakePart(PrimitiveType.Cube, "Stopcock", rt, new Color(0.55f, 0.62f, 0.75f), 2);

            _wallRing = MakePart(PrimitiveType.Cylinder, "WallRing", rt, new Color(0.80f, 0.55f, 0.50f), 3);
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
            Material m = go.GetComponent<Renderer>().material;
            m.color = color;
            if (_materials[slot] != null) Destroy(_materials[slot]);
            _materials[slot] = m;
            return go.transform;
        }

        // Rescaled every frame so Inspector edits show live. Cylinder primitive: 1 across, 2 tall on Y.
        void LayoutParts()
        {
            float od = OuterDiameterM;
            float outsideCannula = LengthM - InsideLengthM;

            _cannula.localScale = new Vector3(od, LengthM * 0.5f, od);
            _cannula.localPosition = new Vector3(0f, 0f, InsideLengthM - LengthM * 0.5f);
            if (CannulaColor != _appliedColor && _materials[0] != null)
            {
                _materials[0].color = CannulaColor;
                _appliedColor = CannulaColor;
            }

            bool housing = DrawHousing && HousingLengthM > 1e-4f;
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

        static void SetShown(Transform t, bool shown)
        {
            if (t != null && t.gameObject.activeSelf != shown) t.gameObject.SetActive(shown);
        }
    }
}
