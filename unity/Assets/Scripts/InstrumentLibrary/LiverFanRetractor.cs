// =====================================================================================================
// LiverFanRetractor: laparoscopic fan liver retractor. Training only, not for clinical use.
//
// Real instrument: a static, passive retractor with thin, flat, blunt stainless leaves stacked face to
// face on one distal rivet. A control on the handle (knob or trigger-and-ratchet, depending on the
// design) spreads the leaves into a fan in one plane. Two size families: 10 mm shaft with 5 leaves
// (about 95 mm tip spread) and 5 mm shaft with 3 leaves (about 42 mm spread). It goes in closed through
// an upper-abdominal port, is fanned under vision, slid under the liver edge (left lobe or segment IV)
// and lifted toward the diaphragm, then held still. It grasps, cuts and seals nothing.
//
// Tasks and steps: chole_cvs only, as an optional exposure aid (lift the liver edge cephalad to open the
// hepatocystic triangle, or push the duodenum down). It completes no step by itself; the chole task
// logic owns every step_complete, and this class never writes step_complete:retract_gallbladder (that
// step is fundus retraction with a grasper). Not used in fls_peg_transfer or fls_pattern_cut.
//
// Tool ID: LibraryIds.LiverRetractor ("liver_retractor"). PROPOSED, not on the AGENTS.md 2.3 list: it
// needs owner approval (contract change to AGENTS.md 2.3, the validator and C's scorer). Until then
// TelemetryHub.RegisterTool refuses it, so no pose lines are written for it.
//
// Action input (LMB or Space): each press toggles the commanded state, closed <-> fanned, with a 0.3 s
// animation (a game choice; a real knob takes several turns). A press mid-animation reverses from the
// current opening. Holding does nothing: the real fan stays open with no grip held. Starts closed, as
// for insertion through a port. No gating: fanning against tissue, pinching tissue between closing
// leaves and withdrawing while fanned are left to the learner, as in the operating room.
//
// Events: none written here (no cut, clip_placed, drop or step_complete). critical_contact:<id> is
// written only by InstrumentBase, from its tip probe, once per contact entry with a critical structure
// while a task runs. With the proposed ID that line is written without a tool field (TelemetryHub
// logs an error), so keep this tool out of task scenes until the ID is approved.
//
// Sources:
//   https://patents.google.com/patent/US5235966A/en  (endoscopic fan retractor mechanism, 5 or 10 mm)
//   https://accessgudid.nlm.nih.gov/devices/10080196270958  (3-finger, 5 mm, 32 cm fan retractor)
//   https://turkjsurg.com/full-text/1821/eng  (fan retractor for liver exposure in lap chole, obesity)
// Blade length, width and thickness are engineering estimates inferred from the listed spread; no
// source states them.
// =====================================================================================================

using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Fan liver retractor (proposed tool ID "liver_retractor"). Derives straight from InstrumentBase:
    /// the leaves fan sideways around one rivet instead of opening as jaws.
    ///
    /// Geometry (pose rule as InstrumentBase: origin = tip of the middle leaf, +Z toward the tip,
    /// meters). The leaves pivot about local Y on a rivet at z = -BladeLength, so the fan lies in the
    /// local X-Z plane and its broad faces point along +/-Y. With the base pose (LookRotation(dir, up))
    /// and the case frame (+Y superior, anterior = -Z) the +Y face is the lifting face: it pushes the
    /// inferior liver edge cephalad. Leaf i sits at its own height in the stack, so leaves never share
    /// a plane. The fan cannot roll: there is no roll input and the base owns the pose.
    ///
    /// Contacts, two layers:
    /// (1) InstrumentBase tip probe, a sphere over the leading edge of the middle leaf (all stacked leaf
    ///     tips when closed). It alone feeds the pose-line Contact and critical_contact.
    /// (2) One capsule per leaf, queried here after the fan angle is applied. BladeTouching is the union
    ///     of the capsule hits and the tip probe set, rebuilt every frame. RetractingStructureId is what
    ///     the fan holds up (non-critical first, then the larger WorldBounds volume, then the lower ID),
    ///     only while fully fanned and visible. It deliberately differs from Contact, which ranks critical
    ///     first. A side-leaf touch on a critical structure turns the tint red but cannot write
    ///     critical_contact (base tip probe only): a known gap for the main B session.
    ///
    /// Limits: no solid collider and no liver displacement (leaves pass through anatomy meshes; any lift
    /// effect belongs to the main B session, using RetractingStructureId). MeshColliders are hollow, so a
    /// leaf buried deeper than the capsule radius inside the liver reports no contact. With 4 leaves the
    /// origin falls in the gap between the middle two; prefer 3 or 5. After SetVisual the model's leaves
    /// are not animated by this class (the capsule queries are computed from the fan angle, not from the
    /// visual, so contacts still work).
    /// Not registered in InstrumentRack; the main B session integrates library instruments.
    /// </summary>
    public class LiverFanRetractor : InstrumentBase
    {
        const float OpenTime = 0.3f;            // s for a full closed <-> fanned travel (game choice)
        const float FannedThreshold = 0.999f;   // Fanned only at full open, so state does not flicker
        const int MinBlades = 3;
        const int MaxBlades = 5;
        const int DefaultBlades = 5;
        const float SleeveOverhang = 0.0005f;   // sleeve runs 0.5 mm past the base shaft's back end
        const float RivetOverhang = 0.0005f;    // rivet head stands 0.5 mm proud of each outer leaf
        const float EndDiscThickness = 0.98f;   // rounded leaf ends a hair thinner than the leaf: no z-fight

        /// <summary>Dimensions of one size family, meters and degrees.</summary>
        struct Preset
        {
            public float BladeLength;     // pivot (rivet) to leaf tip
            public float BladeWidth;
            public float BladeThickness;
            public float StackPitch;      // leaf-to-leaf spacing along local Y, >= thickness + 0.2 mm
            public float HalfFanDeg;      // outer leaf angle at full open
            public float HubLength;
            public float HubDiameter;
            public float RivetDiameter;
            public float SleeveDiameter;  // real shaft diameter, sleeved over the base's 4 mm shaft
            public float ProbeRadius;     // base tip probe
            public float CapsuleRadius;   // per-leaf contact capsule
            public float CapsuleStart;    // capsule starts this far from the rivet along the leaf
        }

        // 10 mm class, 4 or 5 leaves: 90 deg fan, tip spread 2*(L-W/2)*sin45+W = 0.094 m (~95 mm listing).
        static readonly Preset TenMm = new Preset
        {
            BladeLength = 0.065f, BladeWidth = 0.006f, BladeThickness = 0.0008f, StackPitch = 0.001f,
            HalfFanDeg = 45f, HubLength = 0.008f, HubDiameter = 0.010f, RivetDiameter = 0.0025f,
            SleeveDiameter = 0.010f, ProbeRadius = 0.004f, CapsuleRadius = 0.0035f, CapsuleStart = 0.012f,
        };

        // 5 mm class, 3 leaves: 60 deg fan, tip spread about 0.042 m (matches the 42 mm listing).
        static readonly Preset FiveMm = new Preset
        {
            BladeLength = 0.040f, BladeWidth = 0.0035f, BladeThickness = 0.0007f, StackPitch = 0.0009f,
            HalfFanDeg = 30f, HubLength = 0.006f, HubDiameter = 0.005f, RivetDiameter = 0.0018f,
            SleeveDiameter = 0.005f, ProbeRadius = 0.003f, CapsuleRadius = 0.0025f, CapsuleStart = 0.0075f,
        };

        static readonly AnatomyStructure[] NoStructures = new AnatomyStructure[0];

        // ---- InstrumentBase ----
        public override string ToolId { get { return LibraryIds.LiverRetractor; } }
        public override string DisplayName { get { return "fan retractor"; } }
        public override string ActionHelp { get { return "LMB or Space: fan blades open/close"; } }
        /// <summary>Working end from the back of the hub to the leaf tips (0.073 m for 5 leaves).</summary>
        protected override float TipLength { get { Preset p = P; return p.BladeLength + p.HubLength; } }
        /// <summary>Covers the leading edge of the middle leaf (or of every stacked tip when closed).</summary>
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -P.ProbeRadius); } }
        protected override float ProbeRadius { get { return P.ProbeRadius; } }
        /// <summary>
        /// Fan opening carried in the Contract 2 jaw field: 0 closed, 1 fanned (open/closed meaning kept;
        /// whether a non-jaw tool should use this field is for the contract owner to confirm).
        /// </summary>
        public override float Jaw { get { return _fan; } }

        // ---- public state ----
        /// <summary>Number of leaves, 3 to 5 (default 5). Set before Init; clamped and fixed at Init.
        /// 3 uses the 5 mm preset, 4 and 5 the 10 mm preset.</summary>
        public int BladeCount
        {
            get { return _countLocked ? _count : _requestedCount; }
            set
            {
                if (_countLocked) { Debug.LogWarning("[" + ToolId + "] BladeCount is fixed after Init; ignored."); return; }
                _requestedCount = value;
            }
        }

        /// <summary>Commanded state: true = fan open. Press toggles it; the setter is for scripted use
        /// (tests, autopilot). The leaves then move toward it over 0.3 s.</summary>
        public bool FanTarget { get { return _target; } set { _target = value; } }
        /// <summary>Fan opening, 0 closed .. 1 fully fanned.</summary>
        public float FanOpen { get { return _fan; } }
        /// <summary>True only at full open.</summary>
        public bool Fanned { get { return _fan >= FannedThreshold; } }

        /// <summary>
        /// Structure the fan is holding up: null unless fully fanned, visible and a leaf (or the tip) is
        /// touching something. Non-critical first, then the larger WorldBounds volume, then the lower ID.
        /// </summary>
        public string RetractingStructureId
        {
            get { return (Fanned && Visible && _retracting != null) ? _retracting.Id : null; }
        }

        /// <summary>
        /// Structures touched by any leaf capsule or the tip probe this frame. Empty while hidden. Entries
        /// may be destroyed between frames (case unloaded); null-check them.
        /// </summary>
        public IReadOnlyCollection<AnatomyStructure> BladeTouching
        {
            get
            {
                if (!Visible) return NoStructures;
                if (_touchingView == null) _touchingView = new ReadOnlyCollection<AnatomyStructure>(_bladeTouching);
                return _touchingView;
            }
        }

        // ---- private state ----
        int _requestedCount = DefaultBlades;
        int _count = DefaultBlades;
        bool _countLocked;
        bool _target;           // commanded: true = fanned
        float _fan;             // 0 closed .. 1 fanned
        Transform[] _pivots;    // one unscaled pivot per leaf, carries the fan rotation
        float[] _fullAngle;     // leaf angle about local Y at full open, degrees
        float[] _stackY;        // leaf height in the stack, local Y
        AnatomyStructure _retracting;
        bool _bladeOnCritical;
        ReadOnlyCollection<AnatomyStructure> _touchingView;
        readonly List<AnatomyStructure> _bladeTouching = new List<AnatomyStructure>(16);
        readonly Collider[] _hits = new Collider[32];

        int Count { get { return _countLocked ? _count : Mathf.Clamp(_requestedCount, MinBlades, MaxBlades); } }
        Preset P { get { return Count == 3 ? FiveMm : TenMm; } }

        protected override void BuildTip(Transform parent, Color color)
        {
            _count = Mathf.Clamp(_requestedCount, MinBlades, MaxBlades);
            _requestedCount = _count;
            _countLocked = true;

            Preset p = P;
            float L = p.BladeLength;
            float W = p.BladeWidth;
            float T = p.BladeThickness;
            float leaf = L - W * 0.5f;                          // straight part, pivot to tip-disc centre
            float stack = (_count - 1) * p.StackPitch + T;      // 0.0048 m for 5 leaves
            float tipLength = L + p.HubLength;
            Color steel = new Color(0.75f, 0.76f, 0.78f);
            Color hubColor = new Color(0.62f, 0.63f, 0.65f);    // a shade darker, so the hub reads apart
            Color rivetColor = new Color(0.3f, 0.3f, 0.32f);

            // (a) Sleeve: hides the base's 4 mm shaft so the tool reads as the real 10 (or 5) mm shaft.
            // Its front end meets the hub; its back end runs just past the base shaft so no caps coincide.
            float sleeveHalf = (ShaftLength + SleeveOverhang) * 0.5f;
            GameObject sleeve = MakePart(PrimitiveType.Cylinder, "Sleeve", parent, steel);
            sleeve.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            sleeve.transform.localScale = new Vector3(p.SleeveDiameter, sleeveHalf, p.SleeveDiameter);
            sleeve.transform.localPosition = new Vector3(0f, 0f, -tipLength - sleeveHalf);

            // (b) Hub: distal end of the shaft that carries the rivet.
            GameObject hub = MakePart(PrimitiveType.Cylinder, "Hub", parent, hubColor);
            hub.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            hub.transform.localScale = new Vector3(p.HubDiameter, p.HubLength * 0.5f, p.HubDiameter);
            hub.transform.localPosition = new Vector3(0f, 0f, -L - p.HubLength * 0.5f);

            // (c) Rivet: axis along local Y (the stack axis), through every leaf.
            GameObject rivet = MakePart(PrimitiveType.Cylinder, "Rivet", parent, rivetColor);
            rivet.transform.localScale = new Vector3(p.RivetDiameter, stack * 0.5f + RivetOverhang, p.RivetDiameter);
            rivet.transform.localPosition = new Vector3(0f, 0f, -L);

            // (d) Leaves: an unscaled pivot per leaf (never scale it: rotating under a non-uniform scale
            // shears), with a flat leaf and rounded discs at both ends, like a stadium-shaped leaf.
            _pivots = new Transform[_count];
            _fullAngle = new float[_count];
            _stackY = new float[_count];
            for (int i = 0; i < _count; i++)
            {
                _fullAngle[i] = -p.HalfFanDeg + i * (2f * p.HalfFanDeg / (_count - 1)); // 5: -45,-22.5,0,22.5,45
                _stackY[i] = (i - (_count - 1) * 0.5f) * p.StackPitch;

                var pivot = new GameObject("BladePivot_" + i);
                pivot.transform.SetParent(parent, false);
                pivot.transform.localPosition = new Vector3(0f, _stackY[i], -L);
                _pivots[i] = pivot.transform;

                GameObject blade = MakeTipPart(PrimitiveType.Cube, "Blade_" + i, pivot.transform, color);
                blade.transform.localScale = new Vector3(W, T, leaf);
                blade.transform.localPosition = new Vector3(0f, 0f, leaf * 0.5f);

                // Blunt rounded leaf end: a disc of diameter W; the middle leaf's edge sits at z = 0.
                GameObject end = MakeTipPart(PrimitiveType.Cylinder, "BladeTip_" + i, pivot.transform, color);
                end.transform.localScale = new Vector3(W, T * 0.5f * EndDiscThickness, W);
                end.transform.localPosition = new Vector3(0f, 0f, leaf);

                // Rounded root around the rivet, so the leaf corners do not show as it swings.
                GameObject root = MakeTipPart(PrimitiveType.Cylinder, "BladeRoot_" + i, pivot.transform, color);
                root.transform.localScale = new Vector3(W, T * 0.5f * EndDiscThickness, W);
                root.transform.localPosition = Vector3.zero;
            }
            ApplyFan();
        }

        /// <summary>Toggles the commanded state. Mid-animation it reverses from the current opening.</summary>
        public override void Press()
        {
            if (!Built || !Visible) return; // a hidden tool does not take input
            _target = !_target;
        }

        protected override void Tick()
        {
            // Unscaled clock, like TwoJawInstrument, so the fan does not stall if timeScale changes.
            _fan = Mathf.MoveTowards(_fan, _target ? 1f : 0f, Time.unscaledDeltaTime / OpenTime);
            ApplyFan();
            UpdateBladeContacts();
        }

        protected override Color Tint(Color normal)
        {
            // The base already shows yellow on tip contact and red on critical tip contact; add red for
            // any leaf on a critical structure, which the tip probe may not see.
            return _bladeOnCritical ? Color.red : normal;
        }

        protected override void OnReset()
        {
            _target = false;
            _fan = 0f;
            ApplyFan();
            ClearContacts();
        }

        // LateUpdate does not run on an inactive object, so drop the cached set when hidden.
        void OnDisable()
        {
            ClearContacts();
        }

        void ApplyFan()
        {
            if (_pivots == null) return;
            for (int i = 0; i < _pivots.Length; i++)
                if (_pivots[i] != null) _pivots[i].localRotation = Quaternion.Euler(0f, _fullAngle[i] * _fan, 0f);
        }

        void ClearContacts()
        {
            _bladeTouching.Clear();
            _retracting = null;
            _bladeOnCritical = false;
        }

        void UpdateBladeContacts()
        {
            ClearContacts();
            if (!Visible || _fullAngle == null) return;

            // Leaf axes come from the fan angle, not from the pivot Transforms, so contacts keep working
            // after SetVisual replaces the primitives. Same result as pivot_i.TransformPoint(0, 0, z).
            Preset p = P;
            float leafEnd = p.BladeLength - p.BladeWidth * 0.5f;
            Transform t = transform;
            for (int i = 0; i < _count; i++)
            {
                float a = _fullAngle[i] * _fan * Mathf.Deg2Rad;
                Vector3 axis = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                Vector3 rivet = new Vector3(0f, _stackY[i], -p.BladeLength);
                Vector3 p0 = t.TransformPoint(rivet + axis * p.CapsuleStart);
                Vector3 p1 = t.TransformPoint(rivet + axis * leafEnd);
                Collect(Physics.OverlapCapsuleNonAlloc(p0, p1, p.CapsuleRadius, _hits, ~0, QueryTriggerInteraction.Ignore));
            }

            // Tip probe: the same sphere the base queried this frame for Touching (same pose, same
            // centre and radius, so the same set). Re-queried here so no enumerator is boxed per frame.
            Collect(Physics.OverlapSphereNonAlloc(t.TransformPoint(ProbeCenter), ProbeRadius, _hits, ~0, QueryTriggerInteraction.Ignore));

            if (_fan < FannedThreshold) return;

            // What the fan holds up: non-critical first, then the larger bounds volume (liver beats
            // gallbladder), then the lower ordinal ID, so it does not depend on PhysX hit order.
            AnatomyStructure best = null;
            float bestVolume = 0f;
            for (int i = 0; i < _bladeTouching.Count; i++)
            {
                AnatomyStructure s = _bladeTouching[i];
                Vector3 size = s.WorldBounds.size;
                float volume = Mathf.Abs(size.x * size.y * size.z);
                bool better;
                if (best == null) better = true;
                else if (s.Critical != best.Critical) better = !s.Critical;
                else if (volume != bestVolume) better = volume > bestVolume;
                else better = string.CompareOrdinal(s.Id, best.Id) < 0;
                if (!better) continue;
                best = s;
                bestVolume = volume;
            }
            _retracting = best;
        }

        void Collect(int n)
        {
            for (int k = 0; k < n; k++)
            {
                Collider col = _hits[k];
                _hits[k] = null;
                if (col == null) continue;
                // Keeps only anatomy: the tool's own primitive colliders (destroyed a frame late by
                // MakePart) and any scene props have no AnatomyStructure.
                AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
                if (s == null || string.IsNullOrEmpty(s.Id) || _bladeTouching.Contains(s)) continue;
                _bladeTouching.Add(s);
                if (s.Critical) _bladeOnCritical = true;
            }
        }
    }
}
