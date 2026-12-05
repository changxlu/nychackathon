// KittnerDissector: laparoscopic Kittner ("peanut") blunt dissector.
//
// Real instrument: a small rolled cotton or fabric pledget crimped onto the end of a rigid 5 mm
// shaft, 40 to 45 cm long, single use, passed through a 5 mm trocar. No jaw, no ratchet, no energy.
// Used for gentle blunt dissection of soft tissue, swabbing small amounts of fluid, and helping
// control minor bleeding.
//
// Tasks and steps: chole_cvs, mainly clear_triangle (peel peritoneum and fat off the gallbladder
// neck, open windows around cystic_duct and cystic_artery) and expose_cystic_plate (sweep the lower
// gallbladder off the liver bed). Not used in fls_peg_transfer or fls_pattern_cut. The instrument
// never decides a step: step_complete belongs to the chole_cvs task logic.
//
// Tool ID: LibraryIds.Kittner ("kittner"). PROPOSED, not on the AGENTS.md 2.3 list: needs owner
// approval (contract change in AGENTS.md 2.3, the validator and C's scorer). Until then
// TelemetryHub.RegisterTool refuses it, so the tool writes no pose lines.
//
// Action input (hold LMB or Space on desktop, hold the trigger in VR): "sweeping, light pressure
// on tissue". Each new contact entry with a structure while the input is held counts as one blunt
// sweep (SweepCount, LastSweptStructureId). A structure that was absent for less than
// ReentryGraceSeconds is not a new entry, so surface jitter does not inflate the count.
// Touching first and pressing afterwards does not count. Press() does nothing; Jaw stays 0, as for
// the hook (Contract 2 defines jaw as jaw opening; holding the input is not a jaw).
//
// Events: this class writes none. critical_contact:<structure_id> is written by InstrumentBase once
// per contact entry with a critical structure while a task runs.
//
// Scoring honesty (AGENTS.md 2.6): SweepCount cannot be reproduced from the .jsonl (ActionHeld is
// not recorded, a pose line carries one contact, sweeps are counted per frame, not at 30 Hz).
// Show it as coaching or debug text only, never as a score.
//
// Sources:
// - Uses of blunt dissection in the critical view of safety: https://pmc.ncbi.nlm.nih.gov/articles/PMC10201064
// - Laparoscopic Kittner dissector, 5 mm tip, 45 cm shaft, cotton: https://www.deroyal.com/products/surgical/surgical-item/ac-surgical-lapdissect
// - Gauze-tipped laparoscopic dissector, 5 mm wide (closest relative): https://accessgudid.nlm.nih.gov/devices/10887482155261
//
// Sponge length (10 mm) is an estimate: no published head length was found for 5 mm laparoscopic
// versions. Diameter is held at 5 mm so it would pass a 5 mm trocar.
//
// Training only, not for clinical use.

using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Blunt Kittner sponge dissector on a 5 mm shaft. No jaw, no events. Counts blunt sweeps:
    /// new contact entries with a structure while the action input is held.
    /// </summary>
    public class KittnerDissector : InstrumentBase
    {
        // Sponge: prolate ellipsoid along +Z, distal tip at z = 0, spans z -0.010 to 0.
        const float SpongeDiameter = 0.005f;
        const float SpongeLength = 0.010f;
        // Steel crimp ferrule: spans z -0.013 to -0.009, overlapping the sponge base to hide the seam.
        const float FerruleDiameter = 0.0045f;
        const float FerruleLength = 0.004f;
        const float FerruleOverlap = 0.001f;
        const float WorkingEndLength = SpongeLength - FerruleOverlap + FerruleLength; // 0.013 m

        const float FlashSeconds = 0.15f;

        static readonly Color Steel = new Color(0.70f, 0.71f, 0.74f);
        static readonly Color SweepFlash = new Color(0.35f, 0.8f, 1f);

        public override string ToolId { get { return LibraryIds.Kittner; } }
        public override string DisplayName { get { return "kittner"; } }
        public override string ActionHelp { get { return "hold LMB or Space: blunt sweep"; } }
        protected override float TipLength { get { return WorkingEndLength; } }
        // Tip-biased probe over the distal 6 mm of the sponge. It reaches about 0.8 mm past the sponge
        // sideways and 0.5 mm past the tip, less than the cystic artery radius (1.25 mm), so no
        // critical contact is logged while the sponge is visibly clear of a thin tube.
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.003f); } }
        protected override float ProbeRadius { get { return 0.003f; } }

        /// <summary>Blunt sweeps since the last reset: new structure entries while the input was held.</summary>
        public int SweepCount { get; private set; }

        /// <summary>Structure of the latest sweep (critical first, then lowest ID); null until the first sweep.</summary>
        public string LastSweptStructureId { get; private set; }

        /// <summary>A structure must be absent at least this long before touching it again is a new sweep.</summary>
        public float ReentryGraceSeconds = 0.10f;

        // Structures under the probe last frame and this frame (swapped each frame, never reallocated).
        HashSet<AnatomyStructure> _prev = new HashSet<AnatomyStructure>();
        HashSet<AnatomyStructure> _now = new HashSet<AnatomyStructure>();
        // Structure -> Time.unscaledTime it left the probe. Pruned once older than the grace time.
        readonly Dictionary<AnatomyStructure, float> _lastExit = new Dictionary<AnatomyStructure, float>();
        readonly List<AnatomyStructure> _stale = new List<AnatomyStructure>();
        float _flashUntil;
        bool _criticalNow;

        protected override void BuildTip(Transform parent, Color color)
        {
            // Primitive sizes: sphere scale = diameter; cylinder is 2 m tall, so scale.y = half length.
            GameObject ferrule = MakePart(PrimitiveType.Cylinder, "Ferrule", parent, Steel);
            ferrule.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ferrule.transform.localScale = new Vector3(FerruleDiameter, FerruleLength * 0.5f, FerruleDiameter);
            ferrule.transform.localPosition = new Vector3(0f, 0f, -WorkingEndLength + FerruleLength * 0.5f);

            // Non-uniform scale along local Z makes the ellipsoid; no rotation needed.
            GameObject sponge = MakeTipPart(PrimitiveType.Sphere, "Sponge", parent, color);
            sponge.transform.localScale = new Vector3(SpongeDiameter, SpongeDiameter, SpongeLength);
            sponge.transform.localPosition = new Vector3(0f, 0f, -SpongeLength * 0.5f);
        }

        /// <summary>No discrete action: the sweep is the held input, read in Tick.</summary>
        public override void Press() { }

        protected override void Tick()
        {
            float now = Time.unscaledTime;
            float grace = Mathf.Max(0f, ReentryGraceSeconds);

            CollectTouching();

            // Structures that left this frame start their absence clock.
            foreach (AnatomyStructure s in _prev)
                if (s != null && !_now.Contains(s)) _lastExit[s] = now;

            // New entries: in contact now, not last frame, and absent for at least the grace time.
            // Only the count and the highest-priority entry are reported, so no sort is needed.
            int entered = 0;
            AnatomyStructure best = null;
            foreach (AnatomyStructure s in _now)
            {
                if (_prev.Contains(s)) continue;
                float left;
                if (_lastExit.TryGetValue(s, out left) && now - left < grace) continue;
                entered++;
                if (IsHigherPriority(s, best)) best = s;
            }

            // _prev is updated every frame, held or not, so touching first and pressing later is not a sweep.
            if (ActionHeld && entered > 0)
            {
                SweepCount += entered;
                LastSweptStructureId = best.Id;
                _flashUntil = now + FlashSeconds;
            }

            PruneExits(now, grace);

            HashSet<AnatomyStructure> swap = _prev;
            _prev = _now;
            _now = swap;
        }

        protected override Color Tint(Color normal)
        {
            if (_criticalNow) return normal; // keep the base's red warning visible
            if (Time.unscaledTime < _flashUntil) return Color.Lerp(normal, SweepFlash, 0.6f);
            if (ActionHeld) return Color.Lerp(normal, Color.white, 0.25f);
            return normal;
        }

        protected override void OnReset()
        {
            SweepCount = 0;
            LastSweptStructureId = null;
            ClearContactMemory();
        }

        // SetVisible(false) clears the base contacts without calling OnReset, and LateUpdate does not
        // run while inactive. Forget contact state so re-showing the tool on a structure counts right.
        void OnDisable()
        {
            ClearContactMemory();
        }

        void ClearContactMemory()
        {
            _prev.Clear();
            _now.Clear();
            _lastExit.Clear();
            _stale.Clear();
            _flashUntil = 0f;
            _criticalNow = false;
        }

        void CollectTouching()
        {
            _now.Clear();
            _criticalNow = false;
            // Touching is the base's dictionary key collection. foreach on the concrete type uses its
            // struct enumerator and allocates nothing; the interface loop is only a fallback.
            Dictionary<AnatomyStructure, bool>.KeyCollection keys = Touching as Dictionary<AnatomyStructure, bool>.KeyCollection;
            if (keys != null)
            {
                foreach (AnatomyStructure s in keys) AddNow(s);
            }
            else
            {
                foreach (AnatomyStructure s in Touching) AddNow(s);
            }
        }

        void AddNow(AnatomyStructure s)
        {
            if (s == null) return; // destroyed structure (Unity null)
            _now.Add(s);
            if (s.Critical) _criticalNow = true;
        }

        void PruneExits(float now, float grace)
        {
            if (_lastExit.Count == 0) return;
            _stale.Clear();
            foreach (KeyValuePair<AnatomyStructure, float> kv in _lastExit)
                if (kv.Key == null || now - kv.Value >= grace) _stale.Add(kv.Key);
            for (int i = 0; i < _stale.Count; i++) _lastExit.Remove(_stale[i]);
            _stale.Clear();
        }

        // Same rule the base uses for the pose line's contact: critical first, then lowest ordinal ID.
        static bool IsHigherPriority(AnatomyStructure s, AnatomyStructure best)
        {
            if (best == null) return true;
            if (s.Critical != best.Critical) return s.Critical;
            return string.CompareOrdinal(s.Id, best.Id) < 0;
        }
    }
}
