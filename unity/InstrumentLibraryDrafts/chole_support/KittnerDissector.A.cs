// KittnerDissector: laparoscopic blunt peanut (Kittner-type) sponge dissector.
//
// Real instrument: a small rolled cotton or fabric pledget crimped onto the end of a rigid 5 mm
// shaft (40 to 45 cm long), single use, passed through a 5 mm trocar. It has no jaw, no ratchet and
// no energy. Used for gentle blunt dissection of soft tissue, swabbing small amounts of fluid and
// tamponade of minor bleeding. The tip is round, so rolling the shaft changes nothing.
//
// Tasks and steps: chole_cvs, clear_triangle (peel peritoneum and areolar fat off the gallbladder
// neck, open windows around cystic_duct and cystic_artery) and expose_cystic_plate (sweep the lower
// gallbladder off the liver bed). Not used in fls_peg_transfer or fls_pattern_cut. The step_complete
// events belong to the chole_cvs task logic, not to this instrument.
//
// Tool ID: LibraryIds.Kittner ("kittner"). PROPOSED, not on the AGENTS.md 2.3 list: it needs owner
// approval (contract change in AGENTS.md 2.3, the validator and C's scorer). Until then
// TelemetryHub.RegisterTool refuses it, so the tool writes no pose lines.
//
// Action input (held, not toggled; desktop LMB or Space, VR trigger): "sweeping with light pressure".
// Each new contact entry with a structure while the input is held counts as one blunt sweep
// (SweepCount, LastSweptStructureId). Released means positioning or palpating only. Press() does
// nothing and Jaw stays 0, as for the hook: Contract 2 defines jaw as the jaw opening.
//
// Events: this class writes none (no cut, clip_placed, drop or step_complete).
// critical_contact:<id> is written by InstrumentBase once per contact entry with a critical structure
// while a task runs; while the ID is unapproved those lines carry no tool field.
//
// SweepCount cannot be reproduced from the recorded .jsonl (ActionHeld is not recorded, pose lines are
// sampled at 30 Hz and carry one contact), so per AGENTS.md 2.6 it is for coaching or debug text only,
// never a score.
//
// Sources:
//   https://www.deroyal.com/products/surgical/surgical-item/ac-surgical-lapdissect (5 mm Kittner tip, 45 cm, cotton)
//   https://accessgudid.nlm.nih.gov/devices/10887482155261 (gauze-tipped laparoscopic dissector, 5 mm wide)
//   https://pmc.ncbi.nlm.nih.gov/articles/PMC10201064 (critical view of safety, blunt dissection)
//
// Training only, not for clinical use.

using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Blunt sponge dissector (tool ID "kittner", proposed). Same pose rule as InstrumentBase: origin at
    /// the distal tip of the sponge, local +Z from the port pivot toward the tip, meters.
    /// Suggested registry colour: off-white cotton, e.g. (0.95, 0.94, 0.88).
    /// </summary>
    public class KittnerDissector : InstrumentBase
    {
        // Sponge: prolate ellipsoid along +Z, distal tip at z = 0, spanning z -0.010 to 0. The outer
        // diameter stays at or under 5 mm so it would pass a 5 mm trocar. Head length is an estimate
        // (no published spec for the laparoscopic head; the open-surgery sponge is 6.4 x 14.3 mm).
        const float SpongeDiameter = 0.005f;
        const float SpongeLength = 0.010f;
        // Steel crimp ferrule: overlaps the sponge base by 1 mm to hide the seam, spans z -0.013 to -0.009.
        const float FerruleDiameter = 0.0045f;
        const float FerruleLength = 0.004f;
        const float FerruleOverlap = 0.001f;

        // Contact probe biased to the working end: covers the distal 6 mm of the sponge and adds under
        // 1 mm sideways, less than the cystic artery (1.25 mm) and cystic duct (2 mm) tube radii, so a
        // contact is not logged while the sponge is visibly clear of a tube.
        const float ProbeZ = -0.003f;
        const float ProbeR = 0.003f;

        const float FlashSeconds = 0.15f;

        static readonly Color SteelColor = new Color(0.70f, 0.71f, 0.74f);
        static readonly Color SweepFlashColor = new Color(0.35f, 0.8f, 1f);

        public override string ToolId { get { return LibraryIds.Kittner; } }
        public override string DisplayName { get { return "kittner"; } }
        public override string ActionHelp { get { return "hold LMB or Space: blunt sweep"; } }
        // 0.013 m: sponge plus the part of the ferrule behind it. The base shaft starts here.
        protected override float TipLength { get { return SpongeLength - FerruleOverlap + FerruleLength; } }
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, ProbeZ); } }
        protected override float ProbeRadius { get { return ProbeR; } }
        // Jaw: left to the base (always 0). Press(): left to the base (no discrete action).

        /// <summary>
        /// Blunt sweeps since the last ResetTool: new contact entries with a structure while the action
        /// input was held. Counts whether or not a task runs. Coaching or debug only, never a score.
        /// </summary>
        public int SweepCount { get; private set; }

        /// <summary>
        /// Structure of the most recent sweep; null until the first. When several structures enter in one
        /// frame it is the one the pose line's contact field would show (critical first, then lowest ID).
        /// </summary>
        public string LastSweptStructureId { get; private set; }

        /// <summary>
        /// A structure must have been out of contact at least this long before touching it again counts
        /// as a new sweep (0.10 s = 3 pose frames at 30 Hz). Stops surface jitter inflating the count.
        /// </summary>
        public float ReentryGraceSeconds = 0.10f;

        HashSet<AnatomyStructure> _prev = new HashSet<AnatomyStructure>();
        HashSet<AnatomyStructure> _now = new HashSet<AnatomyStructure>();
        readonly Dictionary<AnatomyStructure, float> _lastExit = new Dictionary<AnatomyStructure, float>();
        readonly List<AnatomyStructure> _entered = new List<AnatomyStructure>();
        readonly List<AnatomyStructure> _stale = new List<AnatomyStructure>();
        readonly Dictionary<string, int> _sweepsById = new Dictionary<string, int>(System.StringComparer.Ordinal);
        float _flashUntil;
        bool _touchingCritical;

        /// <summary>Sweeps on one structure since the last ResetTool (0 if none). Coaching or debug only.</summary>
        public int SweepCountOn(string structureId)
        {
            int n;
            return structureId != null && _sweepsById.TryGetValue(structureId, out n) ? n : 0;
        }

        protected override void BuildTip(Transform parent, Color color)
        {
            // Unity cylinder: 2 m tall, 1 m wide, along local Y, so scale.y = half the length and it is
            // turned 90 degrees about X to lie along Z. Not tinted: it is bare steel.
            GameObject ferrule = MakePart(PrimitiveType.Cylinder, "Ferrule", parent, SteelColor);
            ferrule.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ferrule.transform.localScale = new Vector3(FerruleDiameter, FerruleLength * 0.5f, FerruleDiameter);
            ferrule.transform.localPosition = new Vector3(0f, 0f, -(SpongeLength - FerruleOverlap) - FerruleLength * 0.5f);

            // Unity sphere: 1 m diameter, so scale = diameters. Stretching local Z gives the ellipsoid
            // along the shaft axis; no rotation needed. Tinted per frame (contact colours, then Tint).
            GameObject sponge = MakeTipPart(PrimitiveType.Sphere, "Sponge", parent, color);
            sponge.transform.localScale = new Vector3(SpongeDiameter, SpongeDiameter, SpongeLength);
            sponge.transform.localPosition = new Vector3(0f, 0f, -SpongeLength * 0.5f);
        }

        // Runs after the base has updated pose and contacts this frame.
        protected override void Tick()
        {
            float now = Time.unscaledTime;

            // 1. Structures under the sponge now (destroyed ones skipped).
            _now.Clear();
            _touchingCritical = false;
            // The base returns its dictionary's key collection; iterating it as the concrete type uses the
            // struct enumerator and avoids a per-frame boxing allocation. Falls back if that ever changes.
            Dictionary<AnatomyStructure, bool>.KeyCollection keys = Touching as Dictionary<AnatomyStructure, bool>.KeyCollection;
            if (keys != null)
            {
                foreach (AnatomyStructure s in keys) Collect(s);
            }
            else
            {
                foreach (AnatomyStructure s in Touching) Collect(s);
            }

            // 2. Exits: stamp the time each structure left contact.
            foreach (AnatomyStructure s in _prev)
                if (s != null && !_now.Contains(s)) _lastExit[s] = now;

            // 3. New entries, skipping structures that left less than the grace time ago.
            _entered.Clear();
            foreach (AnatomyStructure s in _now)
            {
                if (_prev.Contains(s)) continue;
                float exitAt;
                if (_lastExit.TryGetValue(s, out exitAt) && now - exitAt < ReentryGraceSeconds) continue;
                _entered.Add(s);
            }

            // 4. A new entry while the input is held this frame is a sweep. An entry in the frame the
            // input goes down counts; one in the frame it goes up does not. Touching first and pressing
            // afterwards does not count, because _prev is updated every frame, held or not.
            if (ActionHeld && _entered.Count > 0)
            {
                SortByContactPriority(_entered);
                SweepCount += _entered.Count;
                LastSweptStructureId = _entered[0].Id;
                for (int i = 0; i < _entered.Count; i++)
                {
                    string id = _entered[i].Id;
                    int n;
                    _sweepsById.TryGetValue(id, out n);
                    _sweepsById[id] = n + 1;
                }
                _flashUntil = now + FlashSeconds;
            }

            // 5. Drop exit stamps that no longer matter, then this frame becomes the previous one.
            _stale.Clear();
            foreach (KeyValuePair<AnatomyStructure, float> kv in _lastExit)
                if (kv.Key == null || now - kv.Value >= ReentryGraceSeconds) _stale.Add(kv.Key);
            for (int i = 0; i < _stale.Count; i++) _lastExit.Remove(_stale[i]);
            _stale.Clear();

            HashSet<AnatomyStructure> swap = _prev;
            _prev = _now;
            _now = swap;
        }

        void Collect(AnatomyStructure s)
        {
            if (s == null) return;
            _now.Add(s);
            if (s.Critical) _touchingCritical = true;
        }

        // Critical first, then string.CompareOrdinal on Id: the rule InstrumentBase uses for Contact.
        // Insertion sort in place: the list holds a handful of structures and this allocates nothing.
        static void SortByContactPriority(List<AnatomyStructure> list)
        {
            for (int i = 1; i < list.Count; i++)
            {
                AnatomyStructure item = list[i];
                int j = i - 1;
                while (j >= 0 && RanksBefore(item, list[j]))
                {
                    list[j + 1] = list[j];
                    j--;
                }
                list[j + 1] = item;
            }
        }

        static bool RanksBefore(AnatomyStructure a, AnatomyStructure b)
        {
            if (a.Critical != b.Critical) return a.Critical;
            return string.CompareOrdinal(a.Id, b.Id) < 0;
        }

        protected override Color Tint(Color normal)
        {
            // Never hide the base's red warning on cystic_duct, cystic_artery or common_bile_duct.
            if (_touchingCritical) return normal;
            // Light blue flash confirms a counted sweep.
            if (Time.unscaledTime < _flashUntil) return Color.Lerp(normal, SweepFlashColor, 0.6f);
            // Lighter while held: pressure on the sponge.
            if (ActionHeld) return Color.Lerp(normal, Color.white, 0.25f);
            return normal;
        }

        protected override void OnReset()
        {
            SweepCount = 0;
            LastSweptStructureId = null;
            _sweepsById.Clear();
            _prev.Clear();
            _now.Clear();
            _lastExit.Clear();
            _entered.Clear();
            _flashUntil = 0f;
            _touchingCritical = false;
        }

        // SetVisible(false) clears the base contacts without calling OnReset, and LateUpdate (so Tick)
        // does not run while the tool is inactive. Forget the contact history so showing the tool again
        // starts clean, the same way the base treats it as a new contact entry. Counts are kept.
        void OnDisable()
        {
            _prev.Clear();
            _now.Clear();
            _lastExit.Clear();
            _entered.Clear();
            _flashUntil = 0f;
            _touchingCritical = false;
        }
    }
}
