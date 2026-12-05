// LinearStapler: laparoscopic linear cutting stapler (endocutter).
//
// Real instrument: a single-use reload (45 mm, or 60 mm) on a reusable-per-case handle, passed
// through a 12 mm port. The reload lays six staggered staple rows, three each side, and a knife
// runs between them, so both cut ends are closed by staples (staple line about 45 mm, cut line about
// 42 mm on the 45 mm reload). Single-action jaw: only the upper anvil hinges; the lower cartridge jaw
// stays on the shaft axis. Typical uses: appendix base and mesoappendix; occasionally a wide cystic
// duct in cholecystectomy. Firing across the common bile duct is the classic major duct injury.
//
// Tasks and steps:
// - chole_cvs: optional alternative divider for cystic_duct / cystic_artery (divide_duct,
//   divide_artery). A stapled division writes no clip_placed, so under the current design doc it
//   reads as an unclipped cut until C rules otherwise. Clamping and firing across
//   common_bile_duct is the key teaching case (critical_contact + cut:common_bile_duct).
// - A future appendectomy task (needs new structure IDs). Not used in fls_peg_transfer or
//   fls_pattern_cut. This class never writes step_complete.
//
// Tool ID: "stapler" (LibraryIds.Stapler), PROPOSED, not on the AGENTS.md 2.3 list. Needs owner
// approval (contract change: AGENTS.md 2.3, the validator, C's scorer). Until then TelemetryHub
// refuses to register it (no pose lines) and this class writes no cut line (see Fire).
//
// Action input (LMB or Space, one Press per press, ActionHeld while held):
// - Open: press clamps (anvil closes in about 0.33 s). Allowed in any load state (grasp mode).
// - Clamped on tissue with a live load: press and HOLD FireHoldSeconds (0.6 s) to fire. Releasing
//   earlier is a plain unclamp, so a learner who clamped the wrong structure can back out, as on
//   the real handle. FireHoldSeconds = 0 restores the literal brief: the second press fires.
// - Clamped otherwise (spent load, no loads left, nothing between the jaws): press unclamps.
// - After firing the jaw opens and the load is spent (Fired) until ResetTool, which InstrumentRack
//   calls on every swap-out, swap-in and task reset: "swap the tool to reload", like reloading
//   outside the body. MaxLoads (12) caps firings per instrument; RestockLoads() refills.
//
// Events: cut:<structure_id> only, through LogCut, once per structure that was between the jaws
// both at clamp time and at the firing frame, in ordinal ID order, at the firing frame. Written
// only while a task runs AND only once the tool ID is approved (Ids.IsValidTool). No clip_placed
// (staples are not clips), no drop, no step_complete. critical_contact:<id> comes from
// InstrumentBase; while clamped the contact probe sits on the clamped structure (critical first),
// so its critical_contact precedes its cut in the same frame.
//
// Sources:
// - https://fda.innolitics.com/device/K163454 (45 mm reload: staple line ~45 mm, cut line ~42 mm)
// - https://www.sages.org/meetings/annual-meeting/abstracts-archive/the-advantages-of-endostapler-in-securing-the-base-of-appendix-in-laparoscopic-appendectomy/
//
// Training only, not for clinical use.

using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    public class LinearStapler : TwoJawInstrument
    {
        // Cut zone, tool-local, relative to the hinge (z = -JawLength): starts 3 mm distal of the
        // hinge (heel), runs CutLine, then about 5 mm of nose that is never cut (geometry inferred).
        const float HeelOffset = 0.003f;
        const int Segments = 6;
        const float BoxHalfWidth = 0.004f;    // cartridge is 10 mm wide; tubes must cross the middle
        const float MinBoxHeight = 0.002f;
        const float MaxCellHeight = 0.004f;   // keeps the clamped probe sphere near 5 mm radius
        const float ClosedGapHalf = 0.00075f; // 1.5 mm closed staple height (regular load)

        static readonly Color ShaftGrey = new Color(0.75f, 0.76f, 0.78f);
        static readonly Color NeckGrey = new Color(0.38f, 0.39f, 0.41f);
        static readonly Color LoadBlue = new Color(0.2f, 0.4f, 0.9f);
        static readonly Color SpentGrey = new Color(0.25f, 0.25f, 0.25f);
        static readonly Color SlotDark = new Color(0.08f, 0.08f, 0.09f);
        static readonly Color ArmedOrange = new Color(1f, 0.55f, 0.1f);

        const string HelpHold = "LMB/Space: clamp or release. While clamped: press and hold to fire. Spent: swap tool to reload";
        const string HelpInstant = "LMB/Space: clamp or release. While clamped: press again to fire. Spent: swap tool to reload";

        /// <summary>60 mm reload instead of 45 mm. Set before Init; read once and latched.</summary>
        public bool Reload60;
        /// <summary>Hold time to fire while clamped, seconds. 0 = fire on the second press.</summary>
        public float FireHoldSeconds = 0.6f;
        /// <summary>Firings allowed per instrument (one manufacturer caps a handle at 12).</summary>
        public int MaxLoads = 12;

        /// <summary>The mounted cartridge is spent.</summary>
        public bool Fired { get; private set; }
        /// <summary>Unfired cartridges left, counting the mounted one.</summary>
        public int LoadsRemaining { get { return Mathf.Max(0, MaxLoads - _firedCount); } }
        /// <summary>Firing is armed (clamped, input held, timer running).</summary>
        public bool Armed { get { return _armed; } }

        public override string ToolId { get { return LibraryIds.Stapler; } }
        public override string DisplayName { get { return "linear stapler"; } }
        public override string ActionHelp { get { return FireHoldSeconds > 0f ? HelpHold : HelpInstant; } }

        protected override float JawLength { get { return Use60 ? 0.065f : 0.050f; } }
        protected override float JawOpenAngle { get { return 18f; } }  // tip aperture 15 mm (45) / 20 mm (60)
        protected override float JawSpeed { get { return 3f; } }       // about 0.33 s per travel
        protected override JawInput InputMode { get { return JawInput.Toggle; } }
        protected override bool BothJawsMove { get { return false; } } // only the anvil hinges

        // Open: a 7 mm sphere mid-jaw. Clamped on tissue: a sphere around the jaw cell holding the
        // top clamped structure (critical first, then lowest ID), so pose contact and
        // critical_contact report what is clamped.
        protected override Vector3 ProbeCenter
        {
            get { return _probeOn ? _probeCenter : new Vector3(0f, 0.002f, -JawLength * 0.5f); }
        }
        protected override float ProbeRadius { get { return _probeOn ? _probeRadius : 0.007f; } }

        float CutLine { get { return Use60 ? 0.057f : 0.042f; } }

        bool Use60
        {
            get
            {
                if (!_sizeLatched) { _sizeLatched = true; _size60 = Reload60; } // first read is in Init
                return _size60;
            }
        }

        bool _sizeLatched, _size60;
        int _firedCount;
        bool _armed;
        float _hold;
        float _clampAngle;           // jaw opening (degrees) when the clamp closed
        bool _probeOn;
        Vector3 _probeCenter;
        float _probeRadius;
        Renderer _loadStrip;

        // Allocated once; filled only on clamp and fire, never per frame.
        readonly Collider[] _hits = new Collider[32];
        readonly List<AnatomyStructure> _clamp = new List<AnatomyStructure>();
        readonly List<Vector4> _clampCells = new List<Vector4>(); // local centre xyz, sphere radius w
        readonly List<AnatomyStructure> _now = new List<AnatomyStructure>();
        readonly List<AnatomyStructure> _cut = new List<AnatomyStructure>();

        /// <summary>Refills the instrument (all loads fresh). For the main session, on task start.</summary>
        public void RestockLoads()
        {
            _firedCount = 0;
            Fired = false;
            ApplyLoadColour();
        }

        // ---------------- input ----------------

        public override void Press()
        {
            if (!Built || _armed) return;
            if (!Closed) { SetClosed(true); return; }           // clamp (any load state)
            if (!Fired && LoadsRemaining > 0 && _clamp.Count > 0)
            {
                if (FireHoldSeconds <= 0f) { Fire(); return; }  // literal brief
                _armed = true;
                _hold = 0f;
                return;
            }
            SetClosed(false);                                   // plain release
        }

        protected override void TickVariant()
        {
            if (!_armed) return;
            if (!Closed) { _armed = false; _hold = 0f; return; }
            if (ActionHeld)
            {
                _hold += Time.unscaledDeltaTime;
                if (_hold >= FireHoldSeconds) Fire();
            }
            else
            {
                _armed = false; // tap or early release: unclamp without firing
                _hold = 0f;
                SetClosed(false);
            }
        }

        // ---------------- clamp and fire ----------------

        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            // Query while the jaw is still open: once clamped the gap is 1.5 mm and finds nothing.
            _clampAngle = Jaw * JawOpenAngle;
            QueryJaw(_clampAngle, _clamp, _clampCells);

            int best = -1;
            for (int i = 0; i < _clamp.Count; i++)
            {
                AnatomyStructure s = _clamp[i];
                if (s == null) continue;
                AnatomyStructure b = best >= 0 ? _clamp[best] : null;
                if (b == null
                    || (s.Critical && !b.Critical)
                    || (s.Critical == b.Critical && string.CompareOrdinal(s.Id, b.Id) < 0))
                    best = i;
            }
            if (best >= 0)
            {
                Vector4 c = _clampCells[best];
                _probeCenter = new Vector3(c.x, c.y, c.z);
                _probeRadius = c.w;
                _probeOn = true;
            }
            else _probeOn = false;
            RefreshNow(); // contact (and critical_contact) now reports the clamped structure
        }

        protected override void OnOpened() { ClearClampState(); }

        void Fire()
        {
            _armed = false;
            _hold = 0f;
            if (!Built || !Closed) return;

            RefreshNow(); // pose current; base writes critical_contact for the clamped structure first
            // The tip moves freely while clamped: cut only what is still in the jaw box now.
            QueryJaw(_clampAngle, _now, null);
            _cut.Clear();
            bool tooHard = false;
            for (int i = 0; i < _clamp.Count; i++)
            {
                AnatomyStructure s = _clamp[i];
                if (s == null || !_now.Contains(s)) continue;
                if (s.Tissue == "bone" || s.Tissue == "rigid") tooHard = true;
                _cut.Add(s);
            }
            _now.Clear();

            // Nothing left between the jaws, or tissue that cannot be stapled: release, keep the load.
            if (_cut.Count == 0 || tooHard) { _cut.Clear(); SetClosed(false); return; }

            SortById(_cut); // PhysX order is not stable; reruns must write identical line order
            // Proposed IDs stay silent: TelemetryHub would otherwise write the line without a tool.
            bool canLog = Ids.IsValidTool(ToolId);
            for (int i = 0; i < _cut.Count; i++)
            {
                AnatomyStructure s = _cut[i];
                if (s == null) continue; // a CutMade handler may destroy or split structures
                if (canLog) LogCut(s);
            }
            _cut.Clear();

            Fired = true;
            _firedCount++;
            ApplyLoadColour();
            SetClosed(false); // knife returns, jaw opens
        }

        /// <summary>
        /// Structures inside the open-jaw wedge over the cut zone, tool-local: Segments boxes along
        /// the jaw, each split into cells at most MaxCellHeight tall, from the cartridge face up to
        /// the anvil at the given opening. cells (optional) gets, per structure, the first cell that
        /// held it as (local centre, circumscribed radius). Order follows the fixed cell order.
        /// </summary>
        void QueryJaw(float angleDeg, List<AnatomyStructure> set, List<Vector4> cells)
        {
            set.Clear();
            if (cells != null) cells.Clear();
            float segLen = CutLine / Segments;
            float sin = Mathf.Sin(Mathf.Clamp(angleDeg, 0f, 90f) * Mathf.Deg2Rad);
            float zHinge = -JawLength;
            Quaternion rot = transform.rotation;

            for (int i = 0; i < Segments; i++)
            {
                float dDistal = HeelOffset + (i + 1) * segLen;
                float z = zHinge + HeelOffset + (i + 0.5f) * segLen;
                float h = Mathf.Max(MinBoxHeight, dDistal * sin);
                int slabs = Mathf.Max(1, Mathf.CeilToInt(h / MaxCellHeight - 1e-4f));
                float slabH = h / slabs;
                Vector3 half = new Vector3(BoxHalfWidth, slabH * 0.5f, segLen * 0.5f);

                for (int k = 0; k < slabs; k++)
                {
                    Vector3 c = new Vector3(0f, (k + 0.5f) * slabH, z);
                    int n = Physics.OverlapBoxNonAlloc(transform.TransformPoint(c), half, _hits, rot,
                                                       ~0, QueryTriggerInteraction.Ignore);
                    for (int j = 0; j < n; j++)
                    {
                        Collider col = _hits[j];
                        _hits[j] = null;
                        if (col == null) continue;
                        AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
                        if (s == null || string.IsNullOrEmpty(s.Id) || set.Contains(s)) continue;
                        set.Add(s);
                        if (cells != null) cells.Add(new Vector4(c.x, c.y, c.z, half.magnitude));
                    }
                }
            }
        }

        static void SortById(List<AnatomyStructure> list)
        {
            for (int i = 1; i < list.Count; i++) // insertion sort: a handful of entries, no allocation
            {
                AnatomyStructure x = list[i];
                int j = i - 1;
                while (j >= 0 && string.CompareOrdinal(list[j].Id, x.Id) > 0) { list[j + 1] = list[j]; j--; }
                list[j + 1] = x;
            }
        }

        void ClearClampState()
        {
            _armed = false;
            _hold = 0f;
            _clamp.Clear();
            _clampCells.Clear();
            _now.Clear();
            _cut.Clear();
            _probeOn = false;
        }

        protected override void ResetVariant()
        {
            // ResetTool does not call OnOpened, so clear everything here too.
            ClearClampState();
            if (LoadsRemaining > 0) Fired = false; // fresh cartridge mounted outside the body
            ApplyLoadColour();
        }

        // ---------------- visuals ----------------

        protected override Color Tint(Color normal)
        {
            // Hold progress blends toward orange even over the base's red critical warning: the
            // usual stapled structure (cystic duct) is critical, and the hold must stay visible.
            if (_armed)
                return Color.Lerp(normal, ArmedOrange, FireHoldSeconds > 0f ? Mathf.Clamp01(_hold / FireHoldSeconds) : 1f);
            // Spent and open: dimmed, but never over a contact colour (Contact null = touching nothing).
            if (Fired && !Closed && Contact == null) return Color.Lerp(normal, Color.gray, 0.5f);
            return normal;
        }

        void ApplyLoadColour()
        {
            if (_loadStrip != null) _loadStrip.material.color = Fired ? SpentGrey : LoadBlue;
        }

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            float L = JawLength;
            if (upper)
            {
                // Anvil (moving), 8 x 3.5 mm; its face sits on the closed-gap line.
                GameObject anvil = MakeTipPart(PrimitiveType.Cube, "Anvil", hinge, color);
                anvil.transform.localScale = new Vector3(0.008f, 0.0035f, L);
                anvil.transform.localPosition = new Vector3(0f, ClosedGapHalf + 0.00175f, L * 0.5f);
                return;
            }

            // Cartridge (fixed), 10 x 5.5 mm. Closed stack about 10.5 mm fits a 12 mm port.
            GameObject cart = MakeTipPart(PrimitiveType.Cube, "Cartridge", hinge, color);
            cart.transform.localScale = new Vector3(0.010f, 0.0055f, L);
            cart.transform.localPosition = new Vector3(0f, -ClosedGapHalf - 0.00275f, L * 0.5f);

            // Reload-colour face strip over the staple rows (blue = 1.5 mm closed height),
            // 0.05 mm proud of the cartridge face against z-fighting.
            float cut = CutLine;
            float zMid = HeelOffset + cut * 0.5f;
            GameObject strip = MakePart(PrimitiveType.Cube, "LoadStrip", hinge, LoadBlue);
            strip.transform.localScale = new Vector3(0.006f, 0.0002f, cut);
            strip.transform.localPosition = new Vector3(0f, -ClosedGapHalf + 0.00015f, zMid);
            _loadStrip = strip.GetComponent<Renderer>();

            // Knife slot along the middle, 0.1 mm proud of the strip.
            GameObject slot = MakePart(PrimitiveType.Cube, "KnifeSlot", hinge, SlotDark);
            slot.transform.localScale = new Vector3(0.0006f, 0.0002f, cut);
            slot.transform.localPosition = new Vector3(0f, -ClosedGapHalf + 0.00025f, zMid);

            ApplyLoadColour();
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // 12 mm sleeve over the base's 4 mm shaft (Cylinder: diameter = scale.x, height = 2 * scale.y).
            GameObject sleeve = MakePart(PrimitiveType.Cylinder, "Sleeve12mm", parent, ShaftGrey);
            sleeve.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            sleeve.transform.localScale = new Vector3(0.012f, ShaftLength * 0.5f, 0.012f);
            sleeve.transform.localPosition = new Vector3(0f, 0f, -TipLength - ShaftLength * 0.5f);

            // Darker reload neck, 30 mm, a hair wider and 0.2 mm forward so its caps do not z-fight.
            GameObject neck = MakePart(PrimitiveType.Cylinder, "ReloadNeck", parent, NeckGrey);
            neck.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            neck.transform.localScale = new Vector3(0.0121f, 0.015f, 0.0121f);
            neck.transform.localPosition = new Vector3(0f, 0f, -TipLength - 0.015f + 0.0002f);
        }
    }
}
