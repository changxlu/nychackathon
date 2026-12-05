// EndoloopApplicator: pre-tied ligating loop on a push rod.
//
// Real instrument: a pre-tied suture loop with a sliding knot, carried on a semi-rigid plastic tube
// that is both the shaft and the knot pusher. The loop is pushed out of the tube tip inside the
// abdomen, where the suture's memory holds it open. A grasper in the other hand lifts the target
// through the loop, the tube tip is set on the target line, and pulling the suture while pushing the
// tube runs the knot down until it locks. A ligature is not a clip.
//
// Tasks and steps:
//   - FLS Task 3, ligating loop: loop secured on a pre-marked line at the base of a foam appendage
//     (needs a scene with an appendage and mark from B and a task ID from C; neither exists yet).
//   - Appendix base ligation (no appendix in case_001).
//   - chole_cvs: loop on a wide cystic_duct as an alternative to clips. No step mapping exists; C
//     decides whether a ligature can count for any step (recommended: it does not).
//
// Tool ID: LibraryIds.Endoloop ("endoloop"). PROPOSED, not on the AGENTS.md 2.3 list: it needs owner
// approval and a contract change (2.3, Ids.IsValidTool, the validator and C's scorer). Until then
// TelemetryHub.RegisterTool refuses it, so no pose lines are written for this tool, and the base
// class's critical_contact lines from it carry no tool field and log an error. Keep it out of
// assessed sessions until approved.
//
// Action input (LMB or Space; one Press per press):
//   Press 1  Stowed  -> Deploying -> Open     the loop slides out, radius 0 -> 12.5 mm over 0.25 s
//   Press 2  Open    -> Cinching  -> Cinched  the loop shrinks toward the knot over 0.5 s; at the end
//                                             any structure the loop encircles is recorded as ligated
//   Press 3  Cinched -> Stowed                load a fresh loop (ties already left on anatomy stay)
//   Presses while Deploying or Cinching are ignored (a sliding knot cannot be loosened).
//
// Events: this class writes NONE. No clip_placed (a ligature is not a clip), no cut, no drop, no
// step_complete. critical_contact:<structure_id> comes only from InstrumentBase, from the small tip
// probe at the knot (radius 2.5 mm); the suture loop itself is never a contact probe. Snugging the knot
// onto cystic_duct on purpose will trip critical_contact:cystic_duct, as the clip applier does.
// Ligature results (Cinched, LigatedStructureId(s), Secure, KnotGapM, KnotWorldPosition, LigatureTied)
// are C# only and invisible to C's scorer.
//
// Sources:
//   https://www.flsprogram.org/wp-content/uploads/2014/02/Proficiency-Based-Curriculum-updated-May-2019-v24-.pdf
//   https://uhn.ca/Education/About-Us/Portfolios/Centres-of-Excellence/Temerty_Chang_Telesimulation_Centre/FLS/Pages/skills_modules_tasks.aspx
//   https://pmc.ncbi.nlm.nih.gov/articles/1356442
//
// Training only, not for clinical use.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Pre-tied ligating loop on a push rod (proposed tool ID "endoloop"). Pose rule as InstrumentBase:
    /// origin = tube tip = knot, local +Z from the port pivot toward the tip, meters.
    ///
    /// Loop geometry (local, origin at the knot): a circle tangent to the tip that extends forward along
    /// +Z. With roll = AngleAxis(LoopRollDeg, +Z): u = roll * X, w = +Z, centre c(r) = w*r,
    /// point p(r,t) = c - r*cos(t)*w + r*sin(t)*u, so t = 0 is the knot.
    ///
    /// Encirclement is a one-shot raycast test, run only at Press 2 (animation target) and again at
    /// cinch completion (the result): chords across the disc at &lt;= 1 mm spacing find structures inside
    /// the loop, ring segments find structures the suture line crosses, and only structures inside the
    /// disc that the line does not cross count. The result depends only on the pose at the completion
    /// frame, never on the per-frame animation radius or the frame rate.
    ///
    /// Jaw (0 closed, 1 open) = loop radius / 12.5 mm: Stowed 0, Open 1, animating in between.
    /// No physics: the loop holds no anatomy and has no collider.
    /// </summary>
    public class EndoloopApplicator : InstrumentBase
    {
        public enum LoopState { Stowed, Deploying, Open, Cinching, Cinched }

        // ---- loop and test constants, meters and seconds ----
        const float OpenRadius = 0.0125f;      // 25 mm across when open (brief value; real size unconfirmed)
        const float ClosedRadius = 0.001f;     // empty cinch
        const float DeploySeconds = 0.25f;
        const float CinchSeconds = 0.5f;
        const int Segments = 24;
        const float ChordSpacing = 0.001f;     // <= 1 mm so a 2 mm artery cannot slip between rays
        const float SnugStep = 0.00025f;
        const float SecureGap = 0.002f;
        const float HideBelow = 0.0005f;       // ring hidden below this radius (stowed)
        const float SutureThickness = 0.0008f; // size 0 suture is ~0.35-0.40 mm, drawn 2x for visibility
        const float SegmentOverlap = 1.08f;    // segments overlap slightly so the ring has no gaps
        const float KnotProbeRadius = 0.0025f; // tube is 3.9 to 5 mm across
        const float NoseLength = 0.004f;
        const float NoseDiameter = 0.003f;
        const float KnotDiameter = 0.0018f;
        const int MaxRayHits = 32;

        static readonly Color SutureColor = new Color(0.42f, 0.22f, 0.62f); // violet absorbable monofilament
        static readonly Comparison<string> Ordinal = string.CompareOrdinal;

        /// <summary>Raised once at cinch completion when something was ligated (primary structure). C# only, not telemetry.</summary>
        public static event Action<EndoloopApplicator, AnatomyStructure> LigatureTied;

        /// <summary>
        /// Roll of the loop plane about the shaft, degrees. Set from the inspector or integration only.
        /// 0 = ring as near horizontal as the shaft pitch allows; 90 = ring in the plane that contains
        /// the shaft (roughly horizontal ducts). Note: with the shaft near vertical the base pose
        /// (LookRotation with +Y up) can flip roll, which snaps a non-zero-roll ring plane.
        /// </summary>
        public float LoopRollDeg = 0f;

        public LoopState State { get; private set; }
        public bool Cinched { get { return State == LoopState.Cinched; } }
        /// <summary>Current drawn loop radius, meters (0 when stowed).</summary>
        public float LoopRadius { get { return _r; } }
        /// <summary>Primary ligated structure: critical first, then lowest ordinal ID. Null if none.</summary>
        public string LigatedStructureId { get; private set; }
        /// <summary>Every ligated structure ID, sorted ordinal. Empty if none.</summary>
        public IReadOnlyList<string> LigatedStructureIds
        {
            get { if (_ligatedIdsView == null) _ligatedIdsView = _ligatedIds.AsReadOnly(); return _ligatedIdsView; }
        }
        /// <summary>More than one structure in one tie (for example cystic duct and artery together).</summary>
        public bool MassLigation { get { return _ligatedIds.Count > 1; } }
        /// <summary>Distance from the knot to the primary ligated structure along the shaft axis, meters. -1 when nothing is ligated.</summary>
        public float KnotGapM { get; private set; } = -1f;
        /// <summary>Something is ligated and the knot is within 2 mm of it. A loose loop is not secure.</summary>
        public bool Secure { get; private set; }
        /// <summary>Knot (tube tip) world position at cinch completion, for measuring distance from a mark.</summary>
        public Vector3 KnotWorldPosition { get; private set; }

        public override string ToolId { get { return LibraryIds.Endoloop; } }
        public override string DisplayName { get { return "endoloop"; } }
        public override string ActionHelp { get { return "LMB or Space: deploy loop / cinch / load new loop"; } }
        protected override float TipLength { get { return NoseLength; } }
        protected override Vector3 ProbeCenter { get { return Vector3.zero; } }
        protected override float ProbeRadius { get { return KnotProbeRadius; } }

        public override float Jaw
        {
            get
            {
                switch (State)
                {
                    case LoopState.Stowed: return 0f;
                    case LoopState.Open: return 1f;
                    default: return Mathf.Clamp01(_r / OpenRadius);
                }
            }
        }

        float _r;            // drawn loop radius
        float _timer;
        float _cinchTarget;  // animation target from Press 2
        bool _ringLeft;      // the tool's ring was left on a structure; hide it until a new loop is loaded
        Transform _loopRoot;
        readonly Transform[] _segs = new Transform[Segments];
        readonly RaycastHit[] _rayHits = new RaycastHit[MaxRayHits];
        readonly List<AnatomyStructure> _disc = new List<AnatomyStructure>();
        readonly List<AnatomyStructure> _cut = new List<AnatomyStructure>();
        readonly List<AnatomyStructure> _cand = new List<AnatomyStructure>();
        readonly List<AnatomyStructure> _enc = new List<AnatomyStructure>();
        readonly List<AnatomyStructure> _ligated = new List<AnatomyStructure>();
        readonly List<string> _ligatedIds = new List<string>();
        readonly List<GameObject> _ligatures = new List<GameObject>();
        ReadOnlyCollection<string> _ligatedIdsView;

        // ---------------------------------------------------------------- build

        protected override void BuildTip(Transform parent, Color color)
        {
            // Narrow tube end, where the knot sits.
            GameObject nose = MakeTipPart(PrimitiveType.Cylinder, "Nose", parent, color);
            nose.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            nose.transform.localScale = new Vector3(NoseDiameter, NoseLength * 0.5f, NoseDiameter);
            nose.transform.localPosition = new Vector3(0f, 0f, -NoseLength * 0.5f);

            GameObject knot = MakeTipPart(PrimitiveType.Sphere, "Knot", parent, color);
            knot.transform.localScale = Vector3.one * KnotDiameter;
            knot.transform.localPosition = Vector3.zero;

            // The ring lives under the instrument's own transform, not under the Visual root that
            // SetVisual (owner A's model) destroys. Built once here, never at runtime.
            if (_loopRoot != null) return;
            var root = new GameObject("Loop");
            root.transform.SetParent(transform, false);
            _loopRoot = root.transform;
            for (int i = 0; i < Segments; i++)
            {
                GameObject seg = MakePart(PrimitiveType.Cylinder, "Suture" + i, _loopRoot, SutureColor);
                _segs[i] = seg.transform;
            }
            root.SetActive(false);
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
                    _timer = 0f;
                    State = LoopState.Deploying;
                    break;
                case LoopState.Open:
                    RefreshNow(); // pose and contacts where input put the tip this frame
                    _cinchTarget = ComputeResult();
                    _ligated.Clear(); // the animation target only; the result is recomputed at completion
                    _timer = 0f;
                    State = LoopState.Cinching;
                    break;
                case LoopState.Cinched:
                    LoadNewLoop();
                    break;
                default:
                    break; // Deploying, Cinching: ignored
            }
        }

        // ---------------------------------------------------------------- per frame

        protected override void Tick()
        {
            float dt = Time.unscaledDeltaTime;
            if (State == LoopState.Deploying)
            {
                _timer += dt;
                float k = Mathf.Clamp01(_timer / DeploySeconds);
                _r = OpenRadius * Mathf.SmoothStep(0f, 1f, k);
                if (k >= 1f) { _r = OpenRadius; State = LoopState.Open; }
            }
            else if (State == LoopState.Cinching)
            {
                _timer += dt;
                float k = Mathf.Clamp01(_timer / CinchSeconds);
                _r = Mathf.Lerp(OpenRadius, _cinchTarget, Mathf.SmoothStep(0f, 1f, k));
                if (k >= 1f) CompleteCinch();
            }
            UpdateRing();
        }

        void CompleteCinch()
        {
            // Authoritative result from the pose at this frame.
            float rFinal = ComputeResult();
            _r = rFinal;
            State = LoopState.Cinched;
            KnotWorldPosition = transform.position;

            _ligatedIds.Clear();
            for (int i = 0; i < _ligated.Count; i++) _ligatedIds.Add(_ligated[i].Id);
            _ligatedIds.Sort(Ordinal);

            AnatomyStructure primary = PickPrimary(_ligated);
            if (primary == null)
            {
                // Empty cinch: the closed ring stays on the knot.
                LigatedStructureId = null;
                KnotGapM = -1f;
                Secure = false;
                return;
            }

            LigatedStructureId = primary.Id;
            KnotGapM = MeasureKnotGap(primary, rFinal);
            Secure = KnotGapM <= SecureGap;
            LeaveLigature(primary);

            Action<EndoloopApplicator, AnatomyStructure> handler = LigatureTied;
            if (handler != null)
            {
                try { handler(this, primary); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        void LeaveLigature(AnatomyStructure primary)
        {
            if (_loopRoot == null || primary == null) return;
            UpdateRing(); // closed shape at r_final before copying
            GameObject copy = Instantiate(_loopRoot.gameObject, primary.transform, true);
            copy.name = "Ligature_" + primary.Id;
            // Belt and braces: the copy must never count as part of the structure for any probe.
            foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) { c.enabled = false; Destroy(c); }
            if (!copy.activeSelf) copy.SetActive(true);
            _ligatures.Add(copy);

            // Hide the tool's own ring so pulling the tool away does not drag the tie.
            _ringLeft = true;
            _loopRoot.gameObject.SetActive(false);
        }

        void LoadNewLoop()
        {
            ClearResults();
            State = LoopState.Stowed;
            _r = 0f;
            _timer = 0f;
            _cinchTarget = 0f;
            _ringLeft = false;
            UpdateRing();
        }

        protected override void OnReset()
        {
            LoadNewLoop();
            for (int i = 0; i < _ligatures.Count; i++)
                if (_ligatures[i] != null) Destroy(_ligatures[i]);
            _ligatures.Clear();
        }

        void ClearResults()
        {
            LigatedStructureId = null;
            _ligatedIds.Clear();
            _ligated.Clear();
            KnotGapM = -1f;
            Secure = false;
            KnotWorldPosition = Vector3.zero;
        }

        // ---------------------------------------------------------------- drawing

        void UpdateRing()
        {
            if (_loopRoot == null) return;
            bool show = !_ringLeft && _r >= HideBelow;
            if (_loopRoot.gameObject.activeSelf != show) _loopRoot.gameObject.SetActive(show);
            if (!show) return;

            Vector3 u, w;
            Basis(out u, out w);
            float len = 2f * Mathf.PI * _r / Segments * SegmentOverlap;
            float thick = Mathf.Min(SutureThickness, len); // a 1 mm ring must not render as a blob
            var scale = new Vector3(thick, len * 0.5f, thick); // Unity cylinder is 2 tall at scale 1
            for (int i = 0; i < Segments; i++)
            {
                Transform seg = _segs[i];
                if (seg == null) continue;
                float t = (i + 0.5f) * (2f * Mathf.PI / Segments);
                Vector3 tangent = w * Mathf.Sin(t) + u * Mathf.Cos(t);
                seg.localPosition = LocalPoint(_r, t, u, w);
                seg.localRotation = Quaternion.FromToRotation(Vector3.up, tangent);
                seg.localScale = scale;
            }
        }

        // ---------------------------------------------------------------- geometry

        void Basis(out Vector3 u, out Vector3 w)
        {
            w = Vector3.forward;
            u = Quaternion.AngleAxis(LoopRollDeg, Vector3.forward) * Vector3.right;
        }

        static Vector3 LocalPoint(float r, float t, Vector3 u, Vector3 w)
        {
            return w * (r * (1f - Mathf.Cos(t))) + u * (r * Mathf.Sin(t));
        }

        // ---------------------------------------------------------------- encirclement (one-shot)

        /// <summary>
        /// Final loop radius for the current pose; fills _ligated. About 2.5k raycasts, once per call.
        /// </summary>
        float ComputeResult()
        {
            Physics.SyncTransforms(); // anatomy may have moved (jointed tissue); autosync is off
            _ligated.Clear();
            Vector3 u, w;
            Basis(out u, out w);

            Encircled(OpenRadius, u, w, _cand);
            if (_cand.Count == 0) return ClosedRadius;

            // Shrink in fixed integer steps (no float drift) until the next step would cut a candidate.
            // Non-candidates crossing the ring (a liver edge across the far arc) do not stop it.
            int maxSteps = Mathf.FloorToInt((OpenRadius - ClosedRadius) / SnugStep + 1e-3f);
            int k = 0;
            while (k < maxSteps)
            {
                RingCut(OpenRadius - (k + 1) * SnugStep, u, w, _cut);
                if (AnyShared(_cut, _cand)) break;
                k++;
            }
            float r = OpenRadius - k * SnugStep;

            Encircled(r, u, w, _enc);
            for (int i = 0; i < _enc.Count; i++)
                if (_cand.Contains(_enc[i])) _ligated.Add(_enc[i]);
            return r;
        }

        /// <summary>Structures inside the disc that the ring line does not cross.</summary>
        void Encircled(float r, Vector3 u, Vector3 w, List<AnatomyStructure> into)
        {
            Disc(r, u, w, _disc);
            RingCut(r, u, w, _cut);
            into.Clear();
            for (int i = 0; i < _disc.Count; i++)
                if (!_cut.Contains(_disc[i])) into.Add(_disc[i]);
        }

        /// <summary>Structures the ring line crosses: each segment cast in both directions (backfaces are ignored).</summary>
        void RingCut(float r, Vector3 u, Vector3 w, List<AnatomyStructure> into)
        {
            into.Clear();
            float step = 2f * Mathf.PI / Segments;
            Vector3 prev = transform.TransformPoint(LocalPoint(r, 0f, u, w));
            for (int i = 1; i <= Segments; i++)
            {
                Vector3 next = transform.TransformPoint(LocalPoint(r, i * step, u, w));
                CastBoth(prev, next, into);
                prev = next;
            }
        }

        /// <summary>Structures crossing the disc: two families of parallel chords, spacing &lt;= 1 mm, both directions.</summary>
        void Disc(float r, Vector3 u, Vector3 w, List<AnatomyStructure> into)
        {
            into.Clear();
            int n = Mathf.Max(1, Mathf.CeilToInt(2f * r / ChordSpacing - 1e-3f));
            float spacing = 2f * r / n;
            Vector3 c = w * r;
            for (int j = 0; j < n; j++)
            {
                float s = -r + (j + 0.5f) * spacing;
                float h = Mathf.Sqrt(Mathf.Max(0f, r * r - s * s));
                if (h < 1e-6f) continue;
                // along w, offset along u
                CastBoth(transform.TransformPoint(c + u * s - w * h), transform.TransformPoint(c + u * s + w * h), into);
                // along u, offset along w
                CastBoth(transform.TransformPoint(c + w * s - u * h), transform.TransformPoint(c + w * s + u * h), into);
            }
        }

        void CastBoth(Vector3 a, Vector3 b, List<AnatomyStructure> into)
        {
            CastOne(a, b, into);
            CastOne(b, a, into);
        }

        void CastOne(Vector3 from, Vector3 to, List<AnatomyStructure> into)
        {
            Vector3 d = to - from;
            float len = d.magnitude;
            if (len < 1e-6f) return;
            int n = Physics.RaycastNonAlloc(from, d / len, _rayHits, len, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                AnatomyStructure s = ToStructure(_rayHits[i].collider);
                if (s != null && !into.Contains(s)) into.Add(s);
            }
        }

        static AnatomyStructure ToStructure(Collider col)
        {
            if (col == null) return null;
            AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
            if (s == null || string.IsNullOrEmpty(s.Id)) return null;
            return s;
        }

        static bool AnyShared(List<AnatomyStructure> a, List<AnatomyStructure> b)
        {
            for (int i = 0; i < a.Count; i++) if (b.Contains(a[i])) return true;
            return false;
        }

        /// <summary>Critical first, then lowest ordinal ID (same rule as the base contact).</summary>
        static AnatomyStructure PickPrimary(List<AnatomyStructure> list)
        {
            AnatomyStructure best = null;
            for (int i = 0; i < list.Count; i++)
            {
                AnatomyStructure s = list[i];
                if (s == null) continue;
                if (best == null
                    || (s.Critical && !best.Critical)
                    || (s.Critical == best.Critical && string.CompareOrdinal(s.Id, best.Id) < 0))
                    best = s;
            }
            return best;
        }

        /// <summary>
        /// Ray from the knot along the shaft axis (+w) to the first hit on the ligated structure. The ray
        /// starts one probe radius behind the knot, so a knot pressed slightly into the structure reads 0.
        /// If the ray misses: 0 when the tip probe touches the structure, else the loop diameter (the
        /// structure is inside the loop, so this is an upper bound).
        /// </summary>
        float MeasureKnotGap(AnatomyStructure target, float rFinal)
        {
            Vector3 dir = transform.forward;
            Vector3 start = transform.position - dir * KnotProbeRadius;
            float maxLen = KnotProbeRadius + 2f * OpenRadius;
            int n = Physics.RaycastNonAlloc(start, dir, _rayHits, maxLen, ~0, QueryTriggerInteraction.Ignore);
            float best = float.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                if (ToStructure(_rayHits[i].collider) != target) continue;
                if (_rayHits[i].distance < best) best = _rayHits[i].distance;
            }
            if (!float.IsPositiveInfinity(best)) return Mathf.Max(0f, best - KnotProbeRadius);
            foreach (AnatomyStructure s in Touching) if (s == target) return 0f;
            return 2f * rFinal;
        }
    }
}
