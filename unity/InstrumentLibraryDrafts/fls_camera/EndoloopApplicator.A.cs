// EndoloopApplicator: library instrument, owner B.
//
// Emulates: a pre-tied ligating loop on a push rod. A semi-rigid plastic tube is both the shaft and
// the knot pusher: a sliding knot sits at its narrow distal end and the suture runs back through it
// to a scored, snap-off proximal end. The loop goes in folded inside a 5 mm delivery sleeve, is pushed
// out of the tube tip, and the suture's memory holds it open. A grasper in the other hand passes
// through the loop and lifts the target through it, the tube tip is lowered onto the target line,
// then the surgeon snaps the scored end and pulls the suture while pushing the tube tip against the
// target as counter-pressure: the knot runs down and locks. The tail is cut a few mm above the knot
// with scissors. A loop is a ligature, not a clip.
//
// Tasks and steps:
//   - FLS Task 3, ligating loop: loop secured on a pre-marked line at the base of a foam appendage
//     (proficiency 53 s, <= 1 mm accuracy error, two consecutive repetitions). Needs a scene with an
//     appendage and mark (B) and a task ID with sourced targets (C, Contract 3); neither exists yet.
//     KnotWorldPosition, LoopCenterWorld, LoopNormalWorld and Secure are the hooks a task script uses.
//   - Appendix base ligation (two loops on the base, then divide): no appendix in case_001.
//   - chole_cvs: loop on a wide cystic_duct as an alternative to clips. No step maps to it today; C
//     decides (recommended: a ligature does not complete clip_duct). It never writes clip_placed.
//
// Tool ID: LibraryIds.Endoloop ("endoloop"), PROPOSED, needs owner approval (contract change to
// AGENTS.md 2.3, Ids.IsValidTool, the validator and C's scorer). Until then TelemetryHub.RegisterTool
// refuses it: no pose lines, and the base class's critical_contact lines are written without a tool
// field and log an error. Keep this tool out of assessed sessions until the ID is approved.
//
// Action input (LMB or Space; one Press per press) cycles LoopState:
//   press 1  Stowed -> Deploying -> Open: the loop slides out of the tip and springs open to 25 mm
//            across in 0.25 s. Presses while it opens are ignored.
//   press 2  Open -> Cinching -> Cinched: the loop closes toward the knot over 0.5 s (stands in for
//            snap the scored end, pull the suture, push the tube tip down). Presses while cinching are
//            ignored: a sliding knot cannot be loosened. What the loop encircles when it completes is
//            recorded as LigatedStructureId and a tie is left on that structure.
//   press 3  Cinched -> Stowed: load a fresh loop. Ties already left on tissue stay.
//   ResetTool clears everything and removes the ties left on tissue.
// Technique, as in real use: rest the tube tip (the knot) on the target line BEFORE press 2. The loop
// closes toward the knot, so a tip held away from the tissue leaves a loose tie (Secure false, large
// KnotGapM). A tip pushed INTO the target puts the knot inside it: the loop then runs through the
// tissue instead of around it and nothing is ligated, as a real tube tip cannot sit inside the duct
// it ties. ActionHeld is not used.
//
// Events: this class writes NONE. No clip_placed (a ligature is not a clip), no cut (it does not
// divide; trimming the tail is the scissors' job and is not a structure cut), no drop, no
// step_complete (step logic belongs to the task script). critical_contact:<structure_id> comes only
// from InstrumentBase's tip probe (2.5 mm sphere at the knot, never the suture ring), once per contact
// entry while a task runs. It fires on purpose when the knot is snugged onto cystic_duct, as with the
// clip applier: raise that with C, do not suppress it here. Ligation results are C# only and invisible
// to C's scorer until a ligation event is approved (B's vocabulary, and C must accept it).
//
// Unconfirmed: the real open-loop diameter (25 mm is the brief's value), tube length and diameter,
// knot type, and suture diameter (USP 0 is about 0.35 to 0.40 mm; drawn 0.8 mm for visibility).
//
// Sources:
//   https://www.flsprogram.org/wp-content/uploads/2014/02/Proficiency-Based-Curriculum-updated-May-2019-v24-.pdf
//   https://uhn.ca/Education/About-Us/Portfolios/Centres-of-Excellence/Temerty_Chang_Telesimulation_Centre/FLS/Pages/skills_modules_tasks.aspx
//   https://pmc.ncbi.nlm.nih.gov/articles/1356442
//
// Training only, not for clinical use.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Pre-tied ligating loop on a push rod (proposed tool ID "endoloop"). Pose rule from
    /// InstrumentBase: origin = tip = knot, local +Z from the port pivot toward the tip, meters.
    ///
    /// Loop geometry, tool-local: a circle tangent to the knot that extends forward along +Z.
    /// u = roll * X (roll = LoopRollDeg about +Z), w = +Z, ring normal n = w x u (default +Y, so the
    /// ring lies as flat as the shaft pitch allows). Point p(r, t) = w*r - r*cos(t)*w + r*sin(t)*u;
    /// t = 0 is the knot. Cinching shrinks r, so the loop always closes toward the knot.
    ///
    /// Encirclement is a one-shot raycast test, never per frame and never a contact probe:
    /// Encircled(r) = structures hit by parallel chords across the disc (both families at &lt;= 1 mm
    /// spacing) minus structures the ring line itself crosses. Every ray is cast both ways, because
    /// mesh backfaces are not hit: a ring buried inside a structure therefore sees nothing.
    /// </summary>
    public class EndoloopApplicator : InstrumentBase
    {
        public enum LoopState { Stowed, Deploying, Open, Cinching, Cinched }

        // ---- loop, meters and seconds ----
        /// <summary>Open loop radius: 25 mm across (the brief's value; real loop size unconfirmed).</summary>
        public const float OpenRadius = 0.0125f;
        /// <summary>Radius an empty loop closes to.</summary>
        public const float ClosedRadius = 0.001f;
        /// <summary>Largest knot-to-tissue gap that still counts as a snug tie. A loose loop is an FLS penalty.</summary>
        public const float SecureGap = 0.002f;
        public const float DeploySeconds = 0.25f;
        public const float CinchSeconds = 0.5f;

        const int Segments = 24;
        const float ChordSpacing = 0.001f;    // <= 1 mm, so a 2 mm cystic_artery cannot slip between rays
        const float SnugStep = 0.00025f;
        const float HiddenBelow = 0.0005f;    // ring hidden below this radius (stowed)
        const float SegmentOverlap = 1.08f;   // segments overlap slightly so the drawn ring has no gaps
        const float SutureThickness = 0.0008f; // USP 0 is about 0.35 to 0.40 mm, drawn 2x
        const float GapFanHalfAngleDeg = 80f; // knot-gap rays fan across the disc, +w included
        const int GapFanRays = 17;            // 10 degree steps
        const float TwoPi = 2f * Mathf.PI;
        static readonly int SnugSteps = Mathf.RoundToInt((OpenRadius - ClosedRadius) / SnugStep); // 46

        // ---- working end, meters (origin = knot = tube tip, +Z toward the tip) ----
        // The 0.30 m x 4 mm shaft is built by InstrumentBase (a 3.9 mm carrier tube is close enough).
        const float NoseLength = 0.004f;      // narrow tube end that carries the knot
        const float NoseDiameter = 0.003f;
        const float KnotDiameter = 0.0018f;

        static readonly Color SutureViolet = new Color(0.42f, 0.22f, 0.62f); // dyed absorbable monofilament
        static readonly Comparison<string> Ordinal = string.CompareOrdinal;

        public override string ToolId { get { return LibraryIds.Endoloop; } }
        public override string DisplayName { get { return "ligating loop"; } }
        public override string ActionHelp { get { return "LMB or Space: deploy loop / cinch / load new loop"; } }
        protected override float TipLength { get { return NoseLength; } }
        // Tube tip only (3.9 to 5 mm across). The suture ring is NOT a probe: soft suture around the duct
        // is no injury, and a ring probe would flag cystic_artery beside cystic_duct falsely.
        protected override Vector3 ProbeCenter { get { return Vector3.zero; } }
        protected override float ProbeRadius { get { return 0.0025f; } }

        /// <summary>
        /// Roll of the loop plane about the shaft, degrees. Set from the inspector or integration only,
        /// never from the action input. 0: ring roughly horizontal (encircles roughly vertical
        /// structures). 90: ring in the vertical plane through the shaft, for roughly horizontal ducts.
        /// Near-vertical shafts flip the base pose's roll, so a non-zero value can snap the ring plane.
        /// </summary>
        [Tooltip("Loop plane roll about the shaft, degrees. 0 = ring roughly horizontal, 90 = vertical plane through the shaft.")]
        public float LoopRollDeg = 0f;

        public LoopState State { get; private set; }
        public bool Cinched { get { return State == LoopState.Cinched; } }
        /// <summary>Current loop radius, meters (0 when stowed).</summary>
        public float LoopRadius { get { return _r; } }

        // ---- results, set when a cinch completes ----
        /// <summary>The ligated structure: a critical one first, then the lowest ordinal ID. Null if none.</summary>
        public string LigatedStructureId { get; private set; }
        public AnatomyStructure LigatedStructure { get; private set; }
        /// <summary>Every ligated structure ID, sorted ordinal. Cleared on press 3 and reset: copy to keep.</summary>
        public IReadOnlyList<string> LigatedStructureIds { get { return _ligatedIds; } }
        /// <summary>More than one structure in the tie (teaching point: cystic duct and artery tied together).</summary>
        public bool MassLigation { get { return _ligatedIds.Count > 1; } }
        /// <summary>Knot to the nearest ligated tissue in the loop plane, meters. +Infinity when nothing was measured.</summary>
        public float KnotGapM { get { return _knotGap; } private set { _knotGap = value; } }
        float _knotGap = float.PositiveInfinity;
        /// <summary>Something ligated and the knot snug on it (KnotGapM &lt;= SecureGap).</summary>
        public bool Secure { get; private set; }
        /// <summary>Knot (tube tip) at completion, world meters, so a task script can measure mm from a mark.</summary>
        public Vector3 KnotWorldPosition { get; private set; }
        /// <summary>Centre of the closed loop at completion, world meters.</summary>
        public Vector3 LoopCenterWorld { get; private set; }
        /// <summary>Normal of the loop plane at completion, world, unit length (the tied structure's axis runs roughly along it).</summary>
        public Vector3 LoopNormalWorld { get; private set; }
        /// <summary>Ties left on tissue since the last reset.</summary>
        public int LigaturesLeft
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _ligatures.Count; i++) if (_ligatures[i] != null) n++;
                return n;
            }
        }

        /// <summary>Raised once when a cinch completes with something ligated (the primary structure). C# only, not telemetry.</summary>
        public static event Action<EndoloopApplicator, AnatomyStructure> LigatureTied;

        /// <summary>Loop opening: 0 stowed or fully closed, 1 open (Contract 2 jaw convention).</summary>
        public override float Jaw
        {
            get
            {
                switch (State)
                {
                    case LoopState.Open: return 1f;
                    case LoopState.Deploying:
                    case LoopState.Cinching:
                    case LoopState.Cinched: return Mathf.Clamp01(_r / OpenRadius); // Cinched: r_final / R_open
                    default: return 0f;
                }
            }
        }

        float _r;            // drawn loop radius
        float _phase;        // seconds into Deploying or Cinching (unscaled)
        float _fromR, _targetR;
        bool _ringLeft;      // the tool's own ring is hidden because its tie was left on tissue
        Vector3 _u = Vector3.right; // loop in-plane axis, tool-local, refreshed before every ring test

        Transform _loopRoot;
        readonly Transform[] _seg = new Transform[Segments];
        float _shownR = -1f;
        float _shownRoll;

        readonly List<GameObject> _ligatures = new List<GameObject>();
        readonly List<AnatomyStructure> _ligated = new List<AnatomyStructure>();
        readonly List<AnatomyStructure> _preview = new List<AnatomyStructure>();
        readonly List<AnatomyStructure> _cand = new List<AnatomyStructure>();
        readonly List<AnatomyStructure> _encircled = new List<AnatomyStructure>();
        readonly List<AnatomyStructure> _ringSet = new List<AnatomyStructure>();
        readonly List<AnatomyStructure> _rayScratch = new List<AnatomyStructure>();
        readonly List<string> _ligatedIds = new List<string>();
        readonly RaycastHit[] _rayHits = new RaycastHit[32];

        // ---------------------------------------------------------------- build

        protected override void BuildTip(Transform parent, Color color)
        {
            GameObject nose = MakeTipPart(PrimitiveType.Cylinder, "Nose", parent, color);
            nose.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            nose.transform.localScale = new Vector3(NoseDiameter, NoseLength * 0.5f, NoseDiameter); // cylinder is 2 units tall
            nose.transform.localPosition = new Vector3(0f, 0f, -NoseLength * 0.5f);

            GameObject knot = MakeTipPart(PrimitiveType.Sphere, "Knot", parent, color);
            knot.transform.localScale = Vector3.one * KnotDiameter;
            knot.transform.localPosition = Vector3.zero;

            // The ring hangs off the instrument itself, not off parent: SetVisual(model) destroys parent.
            // Built once here; MakePart's deferred collider removal runs at the end of this frame, long
            // before any copy is parented under anatomy.
            if (_loopRoot != null) return;
            var root = new GameObject("Loop");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;
            _loopRoot = root.transform;
            for (int i = 0; i < Segments; i++)
                _seg[i] = MakePart(PrimitiveType.Cylinder, "LoopSeg_" + i.ToString("00"), _loopRoot, SutureViolet).transform;
            _shownR = -1f;
            UpdateRingVisual(true);
        }

        // ---------------------------------------------------------------- input

        public override void Press()
        {
            if (!Built || !Visible) return;
            switch (State)
            {
                case LoopState.Stowed:
                    _ringLeft = false;
                    _r = 0f;
                    _phase = 0f;
                    State = LoopState.Deploying;
                    break;
                case LoopState.Open:
                    RefreshNow(); // the pose input set this frame, before LateUpdate applies it
                    _fromR = _r;
                    _targetR = ComputeResult(_preview); // animation target only; recomputed at completion
                    _phase = 0f;
                    State = LoopState.Cinching;
                    break;
                case LoopState.Cinched:
                    LoadNewLoop();
                    break;
                // Deploying, Cinching: ignored.
            }
        }

        // Runs in the base LateUpdate after pose and contacts. No allocations except at cinch completion.
        protected override void Tick()
        {
            float dt = Time.unscaledDeltaTime; // same clock as TwoJawInstrument
            if (State == LoopState.Deploying)
            {
                _phase += dt;
                float k = Mathf.Clamp01(_phase / DeploySeconds);
                _r = Mathf.SmoothStep(0f, OpenRadius, k);
                if (k >= 1f)
                {
                    _r = OpenRadius;
                    State = LoopState.Open;
                }
            }
            else if (State == LoopState.Cinching)
            {
                _phase += dt;
                float k = Mathf.Clamp01(_phase / CinchSeconds);
                _r = Mathf.SmoothStep(_fromR, _targetR, k);
                if (k >= 1f) CompleteCinch();
            }
            UpdateRingVisual(false);
        }

        protected override void OnReset()
        {
            LoadNewLoop();
            KnotWorldPosition = Vector3.zero;
            LoopCenterWorld = Vector3.zero;
            LoopNormalWorld = Vector3.zero;
            for (int i = 0; i < _ligatures.Count; i++)
                if (_ligatures[i] != null) Destroy(_ligatures[i]);
            _ligatures.Clear();
        }

        void LoadNewLoop()
        {
            State = LoopState.Stowed;
            _r = 0f;
            _phase = 0f;
            _fromR = 0f;
            _targetR = 0f;
            _ringLeft = false;
            LigatedStructureId = null;
            LigatedStructure = null;
            _ligatedIds.Clear();
            _ligated.Clear();
            _preview.Clear();
            KnotGapM = float.PositiveInfinity;
            Secure = false;
            UpdateRingVisual(true); // null-safe before Init
        }

        // ---------------------------------------------------------------- cinch result

        void CompleteCinch()
        {
            // Authoritative result from the pose at this frame, never from the animated radius.
            float rFinal = ComputeResult(_ligated);
            _r = rFinal; // the drawn ring snaps to it
            State = LoopState.Cinched;
            KnotWorldPosition = transform.position;
            LoopCenterWorld = transform.TransformPoint(Vector3.forward * rFinal);
            LoopNormalWorld = transform.TransformDirection(Vector3.Cross(Vector3.forward, _u));

            if (_ligated.Count == 0)
            {
                UpdateRingVisual(true); // empty cinch: the closed ring stays on the knot
                return;
            }

            AnatomyStructure primary = null;
            for (int i = 0; i < _ligated.Count; i++)
            {
                AnatomyStructure s = _ligated[i];
                if (primary == null
                    || (s.Critical && !primary.Critical)
                    || (s.Critical == primary.Critical && string.CompareOrdinal(s.Id, primary.Id) < 0))
                    primary = s;
            }
            _ligatedIds.Clear();
            for (int i = 0; i < _ligated.Count; i++) _ligatedIds.Add(_ligated[i].Id);
            _ligatedIds.Sort(Ordinal);
            LigatedStructure = primary;
            LigatedStructureId = primary.Id;
            KnotGapM = MeasureKnotGap(rFinal);
            Secure = KnotGapM <= SecureGap;

            // Leave the tie on the tissue, then hide the tool's ring so pulling away does not drag it.
            UpdateRingVisual(true);
            if (_loopRoot != null)
            {
                GameObject tie = Instantiate(_loopRoot.gameObject, primary.transform, true);
                tie.name = "Ligature_" + primary.Id;
                if (!tie.activeSelf) tie.SetActive(true);
                _ligatures.Add(tie);
            }
            _ringLeft = true;
            UpdateRingVisual(true);

            Action<EndoloopApplicator, AnatomyStructure> handler = LigatureTied;
            if (handler != null) handler(this, primary);
        }

        /// <summary>
        /// Shrinks the loop from open until it would cut into something it encircled when open, and
        /// returns that radius. ligatedOut receives what is still encircled there (empty: closed radius).
        /// About 2.5k raycasts, once per call. Depends only on the current pose.
        /// </summary>
        float ComputeResult(List<AnatomyStructure> ligatedOut)
        {
            ligatedOut.Clear();
            Physics.SyncTransforms(); // jointed anatomy may have moved since the last physics step
            _u = RollAxisU();

            Encircled(OpenRadius, _cand);
            if (_cand.Count == 0) return ClosedRadius;

            // Only candidates stop the loop: a liver edge across the far arc does not.
            int k = 0;
            while (k < SnugSteps && !RingCutsAny(OpenRadius - (k + 1) * SnugStep, _cand)) k++;
            float r = OpenRadius - k * SnugStep;

            Encircled(r, _encircled);
            for (int i = 0; i < _encircled.Count; i++)
                if (_cand.Contains(_encircled[i])) ligatedOut.Add(_encircled[i]);
            // Nothing left inside (a sliver slipped out between steps): an empty loop closes fully.
            return ligatedOut.Count > 0 ? r : ClosedRadius;
        }

        // Structures inside the disc that the ring line does not pass through.
        void Encircled(float r, List<AnatomyStructure> into)
        {
            DiscSet(r, into);
            if (into.Count == 0) return;
            RingCut(r, _ringSet);
            for (int i = into.Count - 1; i >= 0; i--)
                if (_ringSet.Contains(into[i])) into.RemoveAt(i);
        }

        // Parallel chords across the disc, one family along w and one along u, spacing <= ChordSpacing.
        // Chords are clipped to the 24-gon's inscribed circle so none pokes outside the drawn ring.
        void DiscSet(float r, List<AnatomyStructure> into)
        {
            into.Clear();
            float rin = r * Mathf.Cos(Mathf.PI / Segments);
            int n = Mathf.Max(1, Mathf.CeilToInt(2f * rin / ChordSpacing));
            float step = 2f * rin / n;
            Vector3 w = Vector3.forward;
            Vector3 c = w * r;
            for (int j = 0; j < n; j++)
            {
                float s = -rin + (j + 0.5f) * step;
                float h = Mathf.Sqrt(Mathf.Max(0f, rin * rin - s * s));
                CastBoth(c + _u * s - w * h, c + _u * s + w * h, into);
                CastBoth(c + w * s - _u * h, c + w * s + _u * h, into);
            }
        }

        // Structures the ring line (24 straight segments) passes through.
        void RingCut(float r, List<AnatomyStructure> into)
        {
            into.Clear();
            for (int i = 0; i < Segments; i++)
                CastBoth(RingPoint(r, i * TwoPi / Segments, _u), RingPoint(r, (i + 1) * TwoPi / Segments, _u), into);
        }

        bool RingCutsAny(float r, List<AnatomyStructure> set)
        {
            for (int i = 0; i < Segments; i++)
            {
                _rayScratch.Clear();
                CastBoth(RingPoint(r, i * TwoPi / Segments, _u), RingPoint(r, (i + 1) * TwoPi / Segments, _u), _rayScratch);
                for (int j = 0; j < _rayScratch.Count; j++)
                    if (set.Contains(_rayScratch[j])) return true;
            }
            return false;
        }

        // Casts the tool-local segment a-b both ways (backfaces are not hit) and adds the structures hit.
        void CastBoth(Vector3 localA, Vector3 localB, List<AnatomyStructure> into)
        {
            Vector3 a = transform.TransformPoint(localA);
            Vector3 b = transform.TransformPoint(localB);
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-6f) return;
            d /= len;
            CastRay(a, d, len, into);
            CastRay(b, -d, len, into);
        }

        void CastRay(Vector3 origin, Vector3 dir, float len, List<AnatomyStructure> into)
        {
            int n = Physics.RaycastNonAlloc(origin, dir, _rayHits, len, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider col = _rayHits[i].collider;
                if (col == null) continue;
                AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
                if (s == null || string.IsNullOrEmpty(s.Id) || into.Contains(s)) continue;
                into.Add(s);
            }
        }

        // Knot to the nearest ligated tissue: rays from the knot across the closed disc (+w and a fan to
        // +-80 degrees in the loop plane), so an off-axis vessel in the tie is still measured.
        float MeasureKnotGap(float r)
        {
            Vector3 knot = transform.position;
            Vector3 w = transform.TransformDirection(Vector3.forward);
            Vector3 u = transform.TransformDirection(_u);
            float best = float.PositiveInfinity;
            float stepDeg = 2f * GapFanHalfAngleDeg / (GapFanRays - 1);
            for (int k = 0; k < GapFanRays; k++)
            {
                float rad = (-GapFanHalfAngleDeg + k * stepDeg) * Mathf.Deg2Rad;
                float cos = Mathf.Cos(rad);
                Vector3 dir = w * cos + u * Mathf.Sin(rad);
                float reach = 2f * r * cos + 0.001f; // chord of the closed loop in this direction, plus 1 mm
                int n = Physics.RaycastNonAlloc(knot, dir, _rayHits, reach, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    Collider col = _rayHits[i].collider;
                    if (col == null || _rayHits[i].distance >= best) continue;
                    AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
                    if (s != null && _ligated.Contains(s)) best = _rayHits[i].distance;
                }
            }
            return best;
        }

        // ---------------------------------------------------------------- geometry and visuals

        Vector3 RollAxisU()
        {
            return Quaternion.AngleAxis(LoopRollDeg, Vector3.forward) * Vector3.right;
        }

        // Ring point, tool-local: circle of radius r tangent to the knot (origin), centred at +Z * r.
        static Vector3 RingPoint(float r, float t, Vector3 u)
        {
            return Vector3.forward * (r - r * Mathf.Cos(t)) + u * (r * Mathf.Sin(t));
        }

        // Places the 24 segments on the ring at radius _r. Only redraws when r or roll changed. No allocations.
        void UpdateRingVisual(bool force)
        {
            if (_loopRoot == null) return;
            bool show = !_ringLeft && _r >= HiddenBelow;
            GameObject go = _loopRoot.gameObject;
            if (go.activeSelf != show) go.SetActive(show);
            if (!show) return;
            if (!force && _r == _shownR && LoopRollDeg == _shownRoll) return;
            _shownR = _r;
            _shownRoll = LoopRollDeg;

            Vector3 u = RollAxisU();
            float len = TwoPi * _r / Segments * SegmentOverlap;
            float thick = Mathf.Min(SutureThickness, len); // a cinched 1 mm loop must not render as a blob
            Vector3 scale = new Vector3(thick, len * 0.5f, thick); // cylinder is 2 units tall along local Y
            for (int i = 0; i < Segments; i++)
            {
                Transform seg = _seg[i];
                if (seg == null) continue;
                float t = (i + 0.5f) * TwoPi / Segments;
                seg.localPosition = RingPoint(_r, t, u);
                seg.localRotation = Quaternion.FromToRotation(Vector3.up, Vector3.forward * Mathf.Sin(t) + u * Mathf.Cos(t));
                seg.localScale = scale;
            }
        }
    }
}
