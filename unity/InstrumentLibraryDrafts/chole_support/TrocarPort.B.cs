using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// TrocarPort: visual and kinematics helper for a laparoscopic port. Not an instrument.
    ///
    /// Real device emulated: the cannula (sleeve) of a laparoscopic trocar left in the abdominal wall
    /// after the obturator is withdrawn, with its seal housing and insufflation stopcock. Every
    /// instrument pivots on it (remote centre of motion). Standard 4-port lap chole: 10 mm umbilical
    /// camera port, 10 mm epigastric port (surgeon's right hand, clip applier), two 5 mm right
    /// subcostal ports. Sim mapping: grasper_L through a 5 mm port (DiameterM 0.005); the shared
    /// right-hand pivot (grasper_R, hook, scissors, clip_applier) through a 10 mm port (0.010).
    ///
    /// Tasks and steps: any task with a fixed instrument pivot (fls_peg_transfer, fls_pattern_cut,
    /// chole_cvs, all steps). It is scenery plus numbers; it does not take part in any step.
    ///
    /// Tool ID: none. Not in InstrumentRack.Registry, not an ITelemetryTool, no LibraryIds entry,
    /// so no contract change is needed.
    /// Action input: none. It never reads ActionHeld or Input.
    /// Events: none. It never calls TelemetryHub and writes no telemetry of any kind.
    /// Physics: none. Every primitive's collider is disabled and destroyed at build, so the port cannot
    /// knock pegs, be grabbed, or show up as a contact.
    ///
    /// Each LateUpdate (execution order 1000, after the rack and the tools):
    ///  1. Source: Instrument (TargetPosition and Pivot, written in Update) if set; else Tip plus the
    ///     Pivot field (if Tip carries a Grasper, its TargetPosition and Pivot are used instead, so the
    ///     port stays coaxial with the drawn shaft regardless of frame order); else nothing.
    ///  2. Direction = unit(tip - pivot). Kept from the last good frame when the tip sits on the pivot,
    ///     when the tool is hidden (swapped out in the rack) or when the input is not finite.
    ///  3. InsertionDepth = |tip - pivot|, OutsideLength = max(0, ShaftLengthM - depth),
    ///     FulcrumRatio = depth / max(OutsideLength, 0.01): the scale of the fulcrum effect
    ///     (tangential hand motion is reversed at the tip and scaled by inside/outside length).
    ///     With no visible tool: depth 0, outside = ShaftLengthM, ratio 0.
    ///  4. ReachMarginM = max real insertion through this port minus depth. Negative means a real
    ///     ShaftLengthM instrument could not reach that deep (the handle would hit the housing).
    ///     Report only: the tip is never moved.
    ///  5. Visual root at the pivot, local +Z = pivot to tip (same axis as InstrumentBase).
    ///
    /// Numbers (meters): outer diameter drawn as nominal bore + 0.0033 (measured 5 mm ports average
    /// 8.3 mm OD, 12 mm ports 15.3 mm, Limperg 2024; 10 mm about 13.3 mm is inferred). Standard
    /// cannula 0.10 long; standard instrument working length 0.33. Housing size is an estimate.
    /// The InstrumentBase drawn shaft ends about 0.312 from the tip, 18 mm short of 0.33; that gap
    /// is expected and documented, not read from the instrument.
    ///
    /// Integration notes for the main B session:
    ///  - Put this component on its own GameObject. Never on an instrument or grasper (or a child of
    ///    one): SetVisible(false) deactivates that object and would freeze and hide the port.
    ///  - A port bound to one InstrumentBase reports HasInstrument = false while that tool is swapped
    ///    out; the cannula stays drawn at the last pivot and direction, as a real port stays in the
    ///    wall. To follow whatever a hand holds, set Instrument (or Tip) to the current tool each frame.
    ///    Grasper is not an InstrumentBase: bind graspers through Tip.
    ///  - With 0.33 m instruments, a centred 0.10 m cannula and a 0.03 m housing, max real depth is
    ///    about 0.25 m, while the peg board centre is about 0.255 m from each scene pivot: the scene
    ///    pivots sit roughly 3 cm too far for real reach (AtHandleStop shows it).
    ///  - If the cannula crowds the camera view, set InsideLengthM to about 0.025 (also more realistic).
    ///  - FulcrumRatio is for HUD and debrief only. It is not in Contract 2 and must not go into
    ///    telemetry; C can recompute it from pose lines.
    ///
    /// Sources:
    ///  https://read.qxmd.com/read/38242350/laparoscopic-trocars-marketed-versus-true-dimensions-a-descriptive-study
    ///  https://pmc.ncbi.nlm.nih.gov/articles/PMC4102265
    ///  https://www.ncbi.nlm.nih.gov/books/NBK448145/
    ///
    /// Training only, not for clinical use.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    public class TrocarPort : MonoBehaviour
    {
        /// <summary>Cannula wall: outer diameter = nominal bore + WallM.</summary>
        public const float WallM = 0.0033f;
        /// <summary>Floor on the outside length in the ratio (caps it at 33 for a 0.33 m shaft).</summary>
        public const float MinOutsideM = 0.01f;
        /// <summary>Below this tip-to-pivot distance the last Direction is kept.</summary>
        public const float MinDirM = 1e-4f;

        const float MaxDirM = 10f;                 // longer than this is bad input, not a pose
        const float MinHousingDiameterM = 0.018f;
        static readonly Vector3 TabSize = new Vector3(0.008f, 0.004f, 0.004f); // long axis radial (+X)
        static readonly Vector3 WallRingScale = new Vector3(0.02f, 0.001f, 0.02f);
        static readonly Color HousingColor = new Color(0.07f, 0.07f, 0.08f);
        static readonly Color TabColor = new Color(0.20f, 0.35f, 0.60f);
        static readonly Color WallRingColor = new Color(0.80f, 0.55f, 0.50f);

        [Header("Source: Instrument, or Tip plus Pivot")]
        public InstrumentBase Instrument;
        public Transform Tip;
        /// <summary>Port pivot, world meters. Overwritten from Instrument (or a Grasper on Tip) each frame.</summary>
        public Vector3 Pivot;
        /// <summary>When Tip carries a Grasper, use its tip target and Pivot (keeps the port coaxial).</summary>
        public bool FollowGrasperPivot = true;
        /// <summary>Draw the cannula even when neither Instrument nor Tip is set (it then sits at Pivot).</summary>
        public bool ShowWhenUnbound = false;

        [Header("Port, meters")]
        /// <summary>Nominal bore: 0.005 for a 5 mm port, 0.010 for a 10 mm port.</summary>
        public float DiameterM = 0.005f;
        public float LengthM = 0.10f;
        /// <summary>Cannula length past the pivot into the body.</summary>
        public float InsideLengthM = 0.05f;
        /// <summary>Real instrument working length, used for OutsideLength and reach.</summary>
        public float ShaftLengthM = 0.33f;
        public float HousingLengthM = 0.03f;
        public bool DrawHousing = true;
        public bool DrawWallRing = false;
        public Color CannulaColor = new Color(0.22f, 0.22f, 0.24f);

        // ---- read-only results, current after this component's LateUpdate (or Refresh) ----
        public float InsertionDepth { get; private set; }
        public float OutsideLength { get; private set; }
        public float FulcrumRatio { get; private set; }
        public float ReachMarginM { get; private set; }
        public bool HasInstrument { get; private set; }
        public bool TipInsideCannula { get; private set; }
        public bool AtHandleStop { get; private set; }
        public Vector3 HandleEnd { get; private set; }
        /// <summary>Unit vector, pivot to tip (into the body).</summary>
        public Vector3 Direction { get { return _direction; } }
        public float OuterDiameterM { get { return DiameterM + WallM; } }
        /// <summary>Deepest a real ShaftLengthM instrument can go before its handle meets the housing.</summary>
        public float MaxInsertionM { get { return ShaftLengthM - (LengthM - InsideLengthM) - HousingLengthM; } }
        /// <summary>The scene-root object holding the primitives (null before the first OnEnable).</summary>
        public GameObject VisualRoot { get { return _root; } }

        Vector3 _direction = Vector3.forward;
        bool _haveDirection;
        Vector3 _lastPivot;
        GameObject _root;
        Transform _cannula, _housing, _tab, _ring;
        Material _cannulaMat, _housingMat, _tabMat, _ringMat;
        Color _appliedColor;
        Transform _tipRef;        // Tip the grasper lookup was done for
        Grasper _tipGrasper;
        Object _checkedBinding;   // source the placement warning was checked for

        /// <summary>
        /// Insertion depth (|tip - pivot|), outside length (max(0, shaft - depth)) and the fulcrum
        /// ratio depth / max(outside, 0.01). Pure; safe to call from tests and other components.
        /// </summary>
        public static float FulcrumRatioFor(Vector3 pivot, Vector3 tip, float shaftLengthM, out float depth, out float outside)
        {
            depth = (tip - pivot).magnitude;
            outside = Mathf.Max(0f, shaftLengthM - depth);
            return depth / Mathf.Max(outside, MinOutsideM);
        }

        void OnEnable()
        {
            Build();
            Refresh();
        }

        void OnDisable()
        {
            if (_root != null) _root.SetActive(false);
        }

        void OnDestroy()
        {
            if (_root != null) Destroy(_root);
            DestroyMat(_cannulaMat);
            DestroyMat(_housingMat);
            DestroyMat(_tabMat);
            DestroyMat(_ringMat);
            _root = null;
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
            Sanitize();
            CheckBinding();

            Vector3 tip, pivot;
            bool bound;
            bool has = ResolveSource(out tip, out pivot, out bound);
            if (Finite(pivot)) _lastPivot = pivot;
            else { pivot = _lastPivot; has = false; }

            float depth = 0f, outside = ShaftLengthM, ratio = 0f;
            if (has)
            {
                Vector3 dir = tip - pivot;
                float d = dir.magnitude;
                if (!(d < MaxDirM)) has = false; // NaN, infinity or nonsense: treat as no tool this frame
                else
                {
                    if (d >= MinDirM) { _direction = dir / d; _haveDirection = true; }
                    ratio = FulcrumRatioFor(pivot, tip, ShaftLengthM, out depth, out outside);
                }
            }
            else if (bound && !_haveDirection)
            {
                // Tool hidden from the start: take its resting direction once so the port is not drawn
                // pointing along world +Z. After that a hidden tool never moves the port.
                Vector3 dir = tip - pivot;
                float d = dir.magnitude;
                if (d >= MinDirM && d < MaxDirM) { _direction = dir / d; _haveDirection = true; }
            }

            HasInstrument = has;
            InsertionDepth = has ? depth : 0f;
            OutsideLength = has ? outside : ShaftLengthM;
            FulcrumRatio = has ? ratio : 0f;
            TipInsideCannula = has && depth < InsideLengthM;
            HandleEnd = pivot - _direction * OutsideLength;
            ReachMarginM = MaxInsertionM - InsertionDepth;
            AtHandleStop = has && ReachMarginM <= 0f;

            if (_root == null) return;
            bool show = enabled && gameObject.activeInHierarchy && (bound || ShowWhenUnbound);
            if (_root.activeSelf != show) _root.SetActive(show);
            if (!show) return;
            _root.transform.SetPositionAndRotation(pivot, LookFor(_direction));
            LayoutParts();
        }

        // ---- source ----

        bool ResolveSource(out Vector3 tip, out Vector3 pivot, out bool bound)
        {
            if (Instrument != null)
            {
                bound = true;
                tip = Instrument.TargetPosition;
                pivot = Finite(Instrument.Pivot) ? Instrument.Pivot : Pivot;
                Pivot = pivot;
                return Instrument.isActiveAndEnabled && Instrument.Visible;
            }
            if (Tip != null)
            {
                bound = true;
                if (!ReferenceEquals(Tip, _tipRef))
                {
                    _tipRef = Tip;
                    _tipGrasper = Tip.GetComponent<Grasper>();
                }
                if (_tipGrasper != null && FollowGrasperPivot)
                {
                    tip = _tipGrasper.TargetPosition;
                    if (Finite(_tipGrasper.Pivot)) Pivot = _tipGrasper.Pivot;
                }
                else tip = Tip.position;
                pivot = Pivot;
                return Tip.gameObject.activeInHierarchy;
            }
            bound = false;
            tip = Pivot;
            pivot = Pivot;
            return false;
        }

        /// <summary>Warns once per binding if this component would be hidden together with the tool.</summary>
        void CheckBinding()
        {
            Object binding = Instrument != null ? (Object)Instrument : Tip;
            if (ReferenceEquals(binding, _checkedBinding)) return;
            _checkedBinding = binding;
            Transform t = Instrument != null ? Instrument.transform : Tip;
            if (t != null && transform.IsChildOf(t))
                Debug.LogWarning("[TrocarPort] " + name + " sits on (or under) the tool it tracks. Hiding that tool "
                                 + "stops and hides the port; put TrocarPort on its own GameObject.");
        }

        // ---- visual ----

        void Build()
        {
            if (_root != null) return;
            _root = new GameObject("TrocarPort_" + name); // scene root: clear of parent scale and SetVisual
            Transform r = _root.transform;
            Quaternion alongZ = Quaternion.Euler(90f, 0f, 0f); // primitive cylinder axis is local Y

            _cannula = MakePart(PrimitiveType.Cylinder, "Cannula", r, CannulaColor, out _cannulaMat);
            _cannula.localRotation = alongZ;
            _appliedColor = CannulaColor;

            _housing = MakePart(PrimitiveType.Cylinder, "Housing", r, HousingColor, out _housingMat);
            _housing.localRotation = alongZ;

            _tab = MakePart(PrimitiveType.Cube, "Stopcock", r, TabColor, out _tabMat);
            _tab.localScale = TabSize;

            _ring = MakePart(PrimitiveType.Cylinder, "WallRing", r, WallRingColor, out _ringMat);
            _ring.localRotation = alongZ; // flat face across the shaft axis
            _ring.localScale = WallRingScale;
            _ring.localPosition = Vector3.zero;

            LayoutParts();
        }

        /// <summary>Sizes every part from the public fields (cheap; Inspector edits show live).</summary>
        void LayoutParts()
        {
            float od = OuterDiameterM;
            float outerEnd = LengthM - InsideLengthM; // cannula length on the handle side of the pivot

            // Cannula: local z from -outerEnd to +InsideLengthM.
            _cannula.localScale = new Vector3(od, LengthM * 0.5f, od);
            _cannula.localPosition = new Vector3(0f, 0f, InsideLengthM - LengthM * 0.5f);

            bool housing = DrawHousing && HousingLengthM >= MinDirM;
            SetActive(_housing, housing);
            SetActive(_tab, housing);
            if (housing)
            {
                float dh = Mathf.Max(MinHousingDiameterM, 2f * od);
                float hz = -outerEnd - HousingLengthM * 0.5f;
                _housing.localScale = new Vector3(dh, HousingLengthM * 0.5f, dh);
                _housing.localPosition = new Vector3(0f, 0f, hz);
                _tab.localPosition = new Vector3(dh * 0.5f + TabSize.x * 0.5f, 0f, hz);
            }

            SetActive(_ring, DrawWallRing);

            if (_cannulaMat != null && CannulaColor != _appliedColor)
            {
                _cannulaMat.color = CannulaColor;
                _appliedColor = CannulaColor;
            }
        }

        static Transform MakePart(PrimitiveType type, string partName, Transform parent, Color color, out Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = partName;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false; // out of the physics scene now, not at end of frame
                Destroy(col);
            }
            go.transform.SetParent(parent, false);
            Renderer rend = go.GetComponent<Renderer>();
            mat = rend.material; // per-part instance, destroyed in OnDestroy
            mat.color = color;
            return go.transform;
        }

        // ---- small helpers ----

        static Quaternion LookFor(Vector3 dir)
        {
            Vector3 up = Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.999f ? Vector3.forward : Vector3.up;
            return Quaternion.LookRotation(dir, up);
        }

        static void SetActive(Transform t, bool on)
        {
            if (t != null && t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
        }

        static void DestroyMat(Material m)
        {
            if (m != null) Destroy(m);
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
