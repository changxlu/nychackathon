// LiverFanRetractor: laparoscopic fan (finger) liver retractor.
//
// Real instrument: thin, flat, blunt stainless leaves stacked face to face on one distal rivet. A
// control on the handle spreads them sideways into a fan in one plane. Inserted closed through a 10 or
// 12 mm port (5 mm for the 3-leaf type), fanned under vision, slid under the liver edge and lifted toward
// the diaphragm, then held still. Static and passive: it does not grasp, cut or seal.
// Two presets (sizes are engineering estimates, no source states leaf length or width):
//   BladeCount 4 or 5: 10 mm class, 65 mm leaves, 90 deg total fan, about 94 mm tip spread.
//   BladeCount 3:      5 mm class, 40 mm leaves, 60 deg total fan, about 42 mm tip spread.
//
// Tasks: chole_cvs, optional exposure aid (lift segment IV / the liver edge cephalad to open the
// hepatocystic triangle, or push the duodenum down). It completes no step by itself; the chole task logic
// owns every step, and this class never writes step_complete:retract_gallbladder (that is fundus
// retraction with a grasper). Not used in fls_peg_transfer or fls_pattern_cut.
//
// Tool ID: LibraryIds.LiverRetractor ("liver_retractor"). PROPOSED, needs owner approval (contract change
// to AGENTS.md 2.3, the validator and C's scorer). Until then TelemetryHub.RegisterTool refuses it, so no
// pose lines are written for it.
//
// Action input (LMB or Space): each press toggles the fan between closed and fanned; the leaves swing
// over 0.3 s (a game choice, a real knob takes several turns). A press mid-swing reverses from where the
// leaves are. Holding the input does nothing extra: a real fan stays open with no grip held.
//
// Events written by this class: none. critical_contact:<structure_id> is written by InstrumentBase only,
// from its tip probe (leading edge of the middle leaf), once per contact entry while a task runs. While the
// ID is unapproved, TelemetryHub writes that line without the tool field and logs an error.
// Known gap for the main B session: a SIDE leaf touching a critical structure turns the leaves red but
// cannot write critical_contact (the base probe is a single sphere at the tip, by design).
//
// No physics: the tool has no collider and does not move the liver; leaves pass visibly through anatomy
// meshes. Fanned and RetractingStructureId are state only, for the main B session to use (for example to
// offset the liver). Leaf contact is computed from the tool pose and fan angle, not from the visual
// transforms, so it keeps working after SetVisual swaps in owner A's model.
//
// Sources:
//   https://accessgudid.nlm.nih.gov/devices/04038653359905  (fan retractor, 10 mm, 5 fingers, 400 mm)
//   https://accessgudid.nlm.nih.gov/devices/10080196270958  (fan retractor, 5 mm, 3 fingers, 32 cm)
//   https://turkjsurg.com/full-text/1821/eng                (fan retractor for liver exposure in lap chole)
//
// Training only, not for clinical use.

using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Fan liver retractor (proposed tool ID liver_retractor). Pose rule as InstrumentBase: origin = tip of
    /// the middle leaf, local +Z from the port pivot toward the tip, meters. The fan opens in the local X-Z
    /// plane; the leaves' broad faces point along +/-Y, so the +Y face is the lifting face.
    /// Jaw = fan fraction (0 closed, 1 fanned). Writes no events.
    /// </summary>
    public class LiverFanRetractor : InstrumentBase
    {
        const float FanTime = 0.3f;              // seconds for a full open or close
        const float FannedAt = 0.999f;           // Fanned only at full open, so state does not flicker mid-swing
        const float CapsuleStart = 0.012f;       // leaf contact starts this far from the rivet (skips hub and roots)
        const float RivetDiameter = 0.0025f;
        const float SleeveHalfLength = 0.1505f;  // covers the base's 0.30 m shaft, 1 mm longer at the back

        static readonly AnatomyStructure[] NoStructures = new AnatomyStructure[0];

        /// <summary>Number of leaves, 3 to 5. Set before Init; clamped and fixed at Init. 3 = 5 mm preset.</summary>
        public int BladeCount = 5;

        public override string ToolId { get { return LibraryIds.LiverRetractor; } }
        public override string DisplayName { get { return "fan retractor"; } }
        public override string ActionHelp { get { return "LMB or Space: fan blades open/close"; } }

        // ---- preset (read before BuildTip by Init for TipLength, so computed from BladeCount until built) ----
        int N { get { return _n > 0 ? _n : Mathf.Clamp(BladeCount, 3, 5); } }
        bool Small { get { return N == 3; } }
        float BladeLength { get { return Small ? 0.040f : 0.065f; } }      // rivet to leaf tip
        float BladeWidth { get { return Small ? 0.0035f : 0.006f; } }
        float BladeThickness { get { return Small ? 0.0007f : 0.0008f; } }
        float StackPitch { get { return Small ? 0.0009f : 0.001f; } }      // >= thickness + 0.2 mm, no z-fight
        float HalfFanAngle { get { return Small ? 30f : 45f; } }           // degrees, outer leaf at full open
        float HubLength { get { return Small ? 0.006f : 0.008f; } }
        float HubDiameter { get { return Small ? 0.005f : 0.010f; } }      // also the sleeve diameter
        float CapsuleRadius { get { return Small ? 0.0025f : 0.0035f; } }
        float TipRadius { get { return Small ? 0.003f : 0.004f; } }

        protected override float TipLength { get { return BladeLength + HubLength; } }
        // Leading edge of the middle leaf (or of every stacked leaf when closed): what slides under the liver.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -TipRadius); } }
        protected override float ProbeRadius { get { return TipRadius; } }

        public override float Jaw { get { return _fan; } }

        /// <summary>Commanded state: true = fan open. Press toggles it.</summary>
        public bool FanTarget { get { return _target; } set { _target = value; } }
        /// <summary>0 closed .. 1 fully fanned.</summary>
        public float FanOpen { get { return _fan; } }
        /// <summary>True only at full open.</summary>
        public bool Fanned { get { return _fan >= FannedAt; } }

        /// <summary>
        /// What the fan holds up: null unless Fanned, visible and a leaf or the tip touches a structure.
        /// Ranking (deterministic): non-critical first, then larger WorldBounds volume (liver beats
        /// gallbladder), then lower ID by ordinal compare. Contact, by contrast, ranks critical first.
        /// A leaf buried deeper than the capsule radius inside a mesh gets no hit (MeshColliders are
        /// hollow), so this goes null there; expected.
        /// </summary>
        public string RetractingStructureId
        {
            get
            {
                if (!Fanned || !Visible || _retracting == null) return null;
                return _retracting.Id;
            }
        }

        /// <summary>Structures touched by any leaf or the tip probe this frame. Empty while hidden.</summary>
        public IReadOnlyCollection<AnatomyStructure> BladeTouching
        {
            get
            {
                if (!Visible) return NoStructures;
                if (_bladeView == null) _bladeView = _blade.AsReadOnly();
                return _bladeView;
            }
        }

        bool _target;      // starts closed, as for insertion through a port
        float _fan;
        int _n;            // leaf count fixed at BuildTip (0 = not built)
        float[] _angles;   // full-open angle of each leaf, degrees about local Y
        float[] _heights;  // stack offset of each leaf along local Y
        Transform[] _pivots;
        AnatomyStructure _retracting;
        bool _criticalOnBlade;
        readonly Collider[] _hits = new Collider[32];
        readonly List<AnatomyStructure> _blade = new List<AnatomyStructure>(8);
        ReadOnlyCollection<AnatomyStructure> _bladeView;

        public override void Press()
        {
            _target = !_target;
        }

        protected override void BuildTip(Transform parent, Color color)
        {
            _n = Mathf.Clamp(BladeCount, 3, 5);
            BladeCount = _n;
            float L = BladeLength, W = BladeWidth, T = BladeThickness;
            float leaf = L - W * 0.5f;   // leaf body length; a disc of diameter W rounds the end
            float hub = HubLength, D = HubDiameter;
            float stack = (_n - 1) * StackPitch + T;

            // Sleeve: hides the base's 4 mm shaft so the tool reads at its real diameter.
            GameObject sleeve = MakePart(PrimitiveType.Cylinder, "Sleeve", parent, new Color(0.75f, 0.75f, 0.75f));
            sleeve.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            sleeve.transform.localScale = new Vector3(D, SleeveHalfLength, D);
            sleeve.transform.localPosition = new Vector3(0f, 0f, -TipLength - SleeveHalfLength);

            GameObject hubGo = MakePart(PrimitiveType.Cylinder, "Hub", parent, new Color(0.62f, 0.63f, 0.65f));
            hubGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            hubGo.transform.localScale = new Vector3(D, hub * 0.5f, D);
            hubGo.transform.localPosition = new Vector3(0f, 0f, -L - hub * 0.5f);

            // Rivet along local Y, the stack axis.
            GameObject rivet = MakePart(PrimitiveType.Cylinder, "Rivet", parent, new Color(0.3f, 0.3f, 0.32f));
            rivet.transform.localScale = new Vector3(RivetDiameter, stack * 0.5f + 0.0005f, RivetDiameter);
            rivet.transform.localPosition = new Vector3(0f, 0f, -L);

            _angles = new float[_n];
            _heights = new float[_n];
            _pivots = new Transform[_n];
            float step = 2f * HalfFanAngle / (_n - 1);
            for (int i = 0; i < _n; i++)
            {
                _angles[i] = -HalfFanAngle + i * step;
                _heights[i] = (i - (_n - 1) * 0.5f) * StackPitch;

                // Unscaled pivot carries the fan rotation; only the leaf primitives are scaled (no shear).
                Transform pivot = new GameObject("BladePivot_" + i).transform;
                pivot.SetParent(parent, false);
                pivot.localPosition = new Vector3(0f, _heights[i], -L);
                _pivots[i] = pivot;

                GameObject blade = MakeTipPart(PrimitiveType.Cube, "Blade_" + i, pivot, color);
                blade.transform.localScale = new Vector3(W, T, leaf);
                blade.transform.localPosition = new Vector3(0f, 0f, leaf * 0.5f);

                // Blunt rounded leaf end: flat disc, a hair thinner than the leaf so faces are not coplanar.
                // The middle leaf's disc edge sits exactly at z = 0 (the tip).
                GameObject end = MakeTipPart(PrimitiveType.Cylinder, "BladeTip_" + i, pivot, color);
                end.transform.localScale = new Vector3(W, T * 0.48f, W);
                end.transform.localPosition = new Vector3(0f, 0f, leaf);
            }
            ApplyFan();
        }

        protected override void Tick()
        {
            _fan = Mathf.MoveTowards(_fan, _target ? 1f : 0f, Time.unscaledDeltaTime / FanTime);
            ApplyFan();
            UpdateBladeContacts();
        }

        protected override Color Tint(Color normal)
        {
            // The base already turns the leaves yellow / red for the tip probe; this adds side leaves.
            return _criticalOnBlade ? Color.red : normal;
        }

        protected override void OnReset()
        {
            _target = false;
            _fan = 0f;
            ApplyFan();
            ClearBladeState();
        }

        // A hidden tool is inactive and LateUpdate stops, so drop the cached contacts instead of keeping stale ones.
        void OnDisable()
        {
            ClearBladeState();
        }

        void ClearBladeState()
        {
            _blade.Clear();
            _retracting = null;
            _criticalOnBlade = false;
        }

        void ApplyFan()
        {
            if (_pivots == null) return;
            for (int i = 0; i < _pivots.Length; i++)
                if (_pivots[i] != null) _pivots[i].localRotation = Quaternion.Euler(0f, _angles[i] * _fan, 0f);
        }

        void UpdateBladeContacts()
        {
            ClearBladeState();
            if (_angles == null) return;

            // Tip probe: the same sphere the base uses, queried again here so no enumerator is boxed per frame.
            Collect(Physics.OverlapSphereNonAlloc(transform.TransformPoint(ProbeCenter), ProbeRadius,
                _hits, ~0, QueryTriggerInteraction.Ignore));

            // One capsule per leaf, from the tool pose and fan angle (independent of the visual transforms).
            float L = BladeLength;
            float end = L - BladeWidth * 0.5f;
            float r = CapsuleRadius;
            for (int i = 0; i < _angles.Length; i++)
            {
                float a = _angles[i] * _fan * Mathf.Deg2Rad;
                float sx = Mathf.Sin(a), cz = Mathf.Cos(a);
                float y = _heights[i];
                Vector3 p0 = transform.TransformPoint(sx * CapsuleStart, y, -L + cz * CapsuleStart);
                Vector3 p1 = transform.TransformPoint(sx * end, y, -L + cz * end);
                Collect(Physics.OverlapCapsuleNonAlloc(p0, p1, r, _hits, ~0, QueryTriggerInteraction.Ignore));
            }

            for (int i = 0; i < _blade.Count; i++)
            {
                AnatomyStructure s = _blade[i];
                if (s.Critical) _criticalOnBlade = true;
                if (Holds(s, _retracting)) _retracting = s;
            }
        }

        void Collect(int n)
        {
            for (int i = 0; i < n; i++)
            {
                Collider col = _hits[i];
                _hits[i] = null;
                if (col == null) continue;
                // Filters out the tool's own primitive colliders (removed one frame late) and scene props.
                AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
                if (s == null || string.IsNullOrEmpty(s.Id) || _blade.Contains(s)) continue;
                _blade.Add(s);
            }
        }

        // True when a should be reported as held up instead of b.
        static bool Holds(AnatomyStructure a, AnatomyStructure b)
        {
            if (b == null) return true;
            if (a.Critical != b.Critical) return !a.Critical;
            float va = Volume(a.WorldBounds), vb = Volume(b.WorldBounds);
            if (va != vb) return va > vb;
            return string.CompareOrdinal(a.Id, b.Id) < 0;
        }

        static float Volume(Bounds b)
        {
            Vector3 s = b.size;
            return s.x * s.y * s.z;
        }
    }
}
