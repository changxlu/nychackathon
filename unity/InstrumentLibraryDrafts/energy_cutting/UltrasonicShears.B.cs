using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Laparoscopic ultrasonic shears, 5 mm, pistol grip (generic seal-and-divide energy device).
    /// A clamp arm with a tissue pad swings onto a fixed active blade; the blade vibrates lengthwise
    /// and friction heat seals and then divides the vessel held between them.
    ///
    /// Tasks: chole_cvs, right-hand alternative to scissors for divide_artery (and possibly
    /// divide_duct). Not for fls_peg_transfer or fls_pattern_cut. This class writes no
    /// step_complete; task logic decides the steps.
    ///
    /// Tool ID: "ultrasonic_shears" (LibraryIds.UltrasonicShears). PROPOSED, not on the AGENTS.md
    /// 2.3 list: needs owner approval (contract change). Until then TelemetryHub refuses to register
    /// it and this class writes no cut line (see the gate in TryCut).
    ///
    /// Action input (LMB or Space on desktop), single action: only the clamp arm moves.
    /// - Press toggles the clamp closed / open (TwoJawInstrument Toggle).
    /// - Clamped on a structure and still holding the input for ActivateHoldS (1.0 s, a sim
    ///   compression, not a clinical seal time): the shears go Active, the blade turns orange.
    /// - Release ends the activation; the clamp stays closed. An empty clamp never activates.
    ///
    /// Events:
    /// - cut:&lt;structure_id&gt; on the frame the activation starts, once per structure per activation,
    ///   for each structure that was between the jaws at closing AND is inside the jaw bite now.
    ///   If no task is running it retries each frame while still active and in the bite.
    /// - critical_contact:&lt;structure_id&gt; comes from InstrumentBase only (contact sphere entry).
    /// - Nothing else. No activation or thermal event: the event list is closed.
    ///
    /// Telemetry: Jaw 1 open, 0 closed. Force is always null.
    ///
    /// Sources (all dimensions and times here are tunable sim values):
    /// - https://fda.innolitics.com/device/K161693 (5 mm reprocessed ultrasonic shears, vessels up to 7 mm)
    /// - https://image-ppubs.uspto.gov/dirsearch-public/print/downloadPdf/10238416 (ultrasonic cutting and coagulating device)
    /// - https://clinicaltrials.gov/study/NCT01009450 (clipless cholecystectomy with ultrasonic closure)
    ///
    /// Training only, not for clinical use.
    /// </summary>
    public class UltrasonicShears : TwoJawInstrument
    {
        /// <summary>Hold time on a clamped structure before the blade activates, seconds (sim value).</summary>
        public const float ActivateHoldS = 1.0f;

        const float BiteRadius = 0.0015f;
        const float BiteY = -0.0004f;

        static readonly Color Silver = new Color(0.82f, 0.83f, 0.85f);
        static readonly Color Orange = new Color(1f, 0.55f, 0.1f);   // same as the energised hook
        static readonly Color PadWhite = new Color(0.93f, 0.93f, 0.90f);

        public override string ToolId { get { return LibraryIds.UltrasonicShears; } }
        public override string DisplayName { get { return "ultrasonic shears"; } }
        public override string ActionHelp { get { return "LMB or Space: clamp/open. Clamp on tissue and keep holding 1 s: seal + divide"; } }

        protected override float JawLength { get { return 0.0146f; } }
        protected override float JawOpenAngle { get { return 45f; } }
        protected override bool BothJawsMove { get { return false; } }
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.006f); } }
        protected override float ProbeRadius { get { return 0.003f; } }

        /// <summary>True while the blade is activated (orange).</summary>
        public bool Active { get; private set; }

        /// <summary>
        /// Bite capsule sees only MeshColliders (CaseLoader gives each structure mesh one), so a clip
        /// with a primitive collider parented under a tube is not mistaken for the tube.
        /// Set false if structures ever get non-mesh colliders.
        /// </summary>
        public bool BiteMeshCollidersOnly = true;

        float _hold;
        bool _warnedUnapproved;
        Color _bladeColor = Silver;
        readonly List<AnatomyStructure> _clamped = new List<AnatomyStructure>();
        readonly HashSet<AnatomyStructure> _cutThisActivation = new HashSet<AnatomyStructure>();
        readonly Collider[] _biteHits = new Collider[16];
        readonly List<AnatomyStructure> _bite = new List<AnatomyStructure>();
        readonly List<Renderer> _blade = new List<Renderer>();

        // ---- visuals (hinge-local: hinge at tool z = -JawLength, jaw runs +Z to the tip) ----

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            if (upper)
            {
                // Clamp arm, the only moving jaw: keeps the base contact tint.
                GameObject arm = MakeTipPart(PrimitiveType.Cube, "ClampArm", hinge, color);
                arm.transform.localScale = new Vector3(0.00267f, 0.0009f, 0.0146f);
                arm.transform.localPosition = new Vector3(0f, 0.00095f, 0.0073f);

                // Tissue pad under the arm, never tinted. 0.1 mm above the blade when closed.
                GameObject pad = MakePart(PrimitiveType.Cube, "TissuePad", hinge, PadWhite);
                pad.transform.localScale = new Vector3(0.0018f, 0.00045f, 0.0141f);
                pad.transform.localPosition = new Vector3(0f, 0.000325f, 0.00705f);
                return;
            }

            // Fixed active blade: MakePart so the base tint loop never overwrites the activation colour.
            GameObject prox = MakePart(PrimitiveType.Cylinder, "BladeProximal", hinge, Silver);
            prox.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            prox.transform.localScale = new Vector3(0.0016f, 0.0045f, 0.0016f);
            prox.transform.localPosition = new Vector3(0f, -0.0008f, 0.0045f);
            _blade.Add(prox.GetComponent<Renderer>());

            GameObject dist = MakePart(PrimitiveType.Cylinder, "BladeDistal", hinge, Silver);
            dist.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            dist.transform.localScale = new Vector3(0.0011f, 0.002525f, 0.0011f);
            dist.transform.localPosition = new Vector3(0f, -0.0008f, 0.011525f);
            _blade.Add(dist.GetComponent<Renderer>());

            GameObject cap = MakePart(PrimitiveType.Sphere, "BladeCap", hinge, Silver);
            cap.transform.localScale = new Vector3(0.0011f, 0.0011f, 0.0011f);
            cap.transform.localPosition = new Vector3(0f, -0.0008f, 0.01405f);
            _blade.Add(cap.GetComponent<Renderer>());

            _bladeColor = Silver;
        }

        // ---- clamp and activation ----

        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            // Pose is fresh: SetClosed just called RefreshNow. Clamp set = contact sphere AND bite now.
            _clamped.Clear();
            QueryBite();
            for (int i = 0; i < between.Count; i++)
            {
                AnatomyStructure s = between[i];
                if (s != null && _bite.Contains(s) && !_clamped.Contains(s)) _clamped.Add(s);
            }
            _hold = 0f;
            Active = false;
        }

        protected override void OnOpened()
        {
            _clamped.Clear();
            _hold = 0f;
            Active = false;
        }

        protected override void TickVariant()
        {
            if (!Closed || !ActionHeld)
            {
                _hold = 0f;
                Active = false;
                SetBladeColor(Silver);
                return;
            }

            // Same unscaled clock as TelemetryHub t and the jaw, so an overlay pause does not freeze it.
            _hold = Mathf.Min(_hold + Time.unscaledDeltaTime, ActivateHoldS);

            if (!Active && _hold >= ActivateHoldS && _clamped.Count > 0)
            {
                Active = true;
                _cutThisActivation.Clear();
            }

            if (Active)
            {
                QueryBite();
                for (int i = 0; i < _clamped.Count; i++)
                {
                    AnatomyStructure s = _clamped[i];
                    if (s == null || _cutThisActivation.Contains(s) || !_bite.Contains(s)) continue;
                    // Marked only when the line was written, so an activation that began before
                    // task_start still reports its cut once the task runs (same as the hook).
                    if (TryCut(s)) _cutThisActivation.Add(s);
                }
                SetBladeColor(Orange);
            }
            else if (_clamped.Count > 0)
            {
                // Arming: a slight warm-up so the 1 s wait does not read as broken.
                SetBladeColor(Color.Lerp(Silver, Orange, 0.35f * (_hold / ActivateHoldS)));
            }
            else
            {
                SetBladeColor(Silver); // empty clamp: nothing happens
            }
        }

        protected override void ResetVariant()
        {
            _clamped.Clear();
            _cutThisActivation.Clear();
            _bite.Clear();
            _hold = 0f;
            Active = false;
            SetBladeColor(Silver);
        }

        void OnDisable()
        {
            // Hidden tool: drop the activation so nothing fires from a stale clamp when shown again.
            _clamped.Clear();
            _hold = 0f;
            Active = false;
            SetBladeColor(Silver);
        }

        /// <summary>
        /// Writes cut:&lt;id&gt; only when the tool ID is approved for telemetry. Otherwise TelemetryHub
        /// would write the line with the tool stripped: unattributed evidence (AGENTS.md 2.6).
        /// </summary>
        bool TryCut(AnatomyStructure s)
        {
            if (!Ids.IsValidTool(ToolId))
            {
                if (!_warnedUnapproved)
                {
                    _warnedUnapproved = true;
                    Debug.LogWarning("[" + ToolId + "] tool ID not approved for telemetry yet; cut events are not written.");
                }
                return false;
            }
            return LogCut(s);
        }

        /// <summary>Structures inside the jaw bite right now (thin capsule along the blade) into _bite.</summary>
        void QueryBite()
        {
            _bite.Clear();
            Vector3 a = transform.TransformPoint(new Vector3(0f, BiteY, -JawLength + 0.001f));
            Vector3 b = transform.TransformPoint(new Vector3(0f, BiteY, -0.001f));
            int n = Physics.OverlapCapsuleNonAlloc(a, b, BiteRadius, _biteHits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider col = _biteHits[i];
                _biteHits[i] = null;
                if (col == null) continue;
                if (BiteMeshCollidersOnly && !(col is MeshCollider)) continue;
                AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
                if (s == null || string.IsNullOrEmpty(s.Id) || _bite.Contains(s)) continue;
                _bite.Add(s);
            }
        }

        void SetBladeColor(Color c)
        {
            if (c == _bladeColor) return;
            _bladeColor = c;
            for (int i = 0; i < _blade.Count; i++)
                if (_blade[i] != null) _blade[i].material.color = c;
        }
    }
}
