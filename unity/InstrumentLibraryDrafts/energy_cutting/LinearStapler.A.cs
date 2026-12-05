// LinearStapler: laparoscopic linear cutting stapler (endocutter).
//
// Real instrument: a handle with a 12 mm shaft (working lengths about 28, 34 or 44 cm) and a single-use
// 45 or 60 mm reload. The reload lays six staggered staple rows, three each side, and a knife runs between
// them as the staples form, so both cut ends are closed. Single-action jaw: the anvil swings onto the
// fixed cartridge jaw. Open jaws are a "grasp mode": the surgeon can clamp, release and reposition freely
// until committing to fire. After firing the knife returns, the jaw opens, and the instrument is withdrawn
// and reloaded outside the patient. An interlock stops a spent reload from firing again, and a handle
// allows a capped number of firings (12 on one common design, 25 on another).
// Typical use: appendix base and mesoappendix; occasionally a wide cystic duct in cholecystectomy.
// Firing across the common bile duct is the classic major bile duct injury.
//
// Use in training:
//   chole_cvs: optional alternative divider for cystic_duct / cystic_artery (steps divide_duct,
//     divide_artery). Under docs/chole-cvs-design.md a stapled division has no clip_placed lines, so C's
//     scorer will flag it as an unclipped cut until C rules on staplers. Firing across common_bile_duct
//     gives critical_contact:common_bile_duct and cut:common_bile_duct: the key teaching case.
//   A future appendectomy task (not in contracts; needs new structure IDs from A and C).
//   Not used in fls_peg_transfer or fls_pattern_cut. Never writes step_complete (task logic does).
//
// Tool ID: "stapler" (LibraryIds.Stapler), PROPOSED, needs owner approval (contract change: AGENTS.md 2.3,
// the validator, C's scorer). TelemetryHub.RegisterTool refuses it, so there are no pose lines.
//
// Action input (LMB or Space on desktop, VR trigger through the same Press / ActionHeld):
//   open                                     press = clamp (the anvil closes in about 0.33 s)
//   clamped on tissue, loaded                press and HOLD FireHoldSeconds (0.6 s) = fire; let go
//                                            earlier = release without firing (back out of a bad clamp)
//   clamped on nothing, or the reload spent  press = release (grasp mode)
//   FireHoldSeconds = 0 restores the literal brief: the second press fires at once.
//   Hold-to-fire is a deviation from the brief that needs the lead's OK: with one input and instant fire
//   a learner who clamps the common bile duct cannot back out, and real staplers allow unclamping before
//   firing. The hold also stands in for the pre-fire compression pause. The firing trigger stays locked
//   until the jaw is fully clamped, as on the real handle.
//   A spent reload still clamps and releases but cannot fire. ResetTool mounts a fresh reload while
//   LoadsRemaining > 0; InstrumentRack calls ResetTool on every swap and task reset, so "swap the tool to
//   reload" matches reloading outside the body. RestockLoads() refills the handle (call on task start).
//
// Events written:
//   cut:<structure_id>  by this class, at the firing frame, once per structure in the cut set (what was
//     clamped in the jaw's cut zone AND is still there at firing), in ordinal ID order (AGENTS.md 2.6
//     reproducibility), through LogCut, so only while a task runs, and only while Ids.IsValidTool("stapler")
//     is true, i.e. after the owner approves the ID. Until then a firing spends the reload and writes
//     nothing (LogCut is not called, so CutMade is not raised either).
//   critical_contact:<structure_id> is written by InstrumentBase alone, on contact entry. While clamped,
//     the contact probe moves onto the clamped critical structures, so their critical_contact line comes
//     before any cut line for them. KNOWN LEAK, not fixable here: the base still writes critical_contact
//     for this unregistered ID, and TelemetryHub writes it without a tool field. The main session must gate
//     that in InstrumentBase or TelemetryHub until the ID is approved.
//   Never: clip_placed (staples are not clips; it would corrupt C's clip counts), drop, step_complete,
//     task or overlay events. There is no staple event in the closed list.
//   No firing on tissue marked bone or rigid (stands in for tissue too thick to staple): release, no event,
//   reload kept. If the clamped tissue has slipped out of the jaw by the time of firing (the tool moves
//   freely while clamped), the jaw opens with no event and the reload is kept.
//
// Known limits: no articulation (the real handle articulates 45 degrees or more), and the rack gives the
// tool the swapped grasper's port pivot, so some approach angles are impossible. Non-convex MeshColliders
// are surfaces: a structure that wholly encloses the jaw is not found. LogCut has no cross-tool debounce:
// stapling a tube already cut by scissors writes a second cut line (task logic must debounce).
// Bootstrap sets the camera nearClipPlane to 0.02 m, which can clip a working end held close to the scope.
//
// Dimensions (meters): jaw 0.050 (0.065 with Reload60) = staple line plus ~3 mm heel and ~5 mm nose
// (inferred); cut line 0.042 (45 mm reload; seen only in a search summary of the FDA listing below) and
// ~0.057 (60 mm, inferred); open angle 18 deg (tip gap ~15 mm, fitted to reported 60 mm aperture figures);
// closed gap 1.5 mm (regular 1.5 mm closed staple height); anvil 8 x 3.5 mm, cartridge 10 x 5.5 mm (inferred).
//
// Sources:
//   https://fda.innolitics.com/device/K163454  (45 mm articulating endocutter: ~45 mm staple line, ~42 mm cut)
//   https://www.sages.org/meetings/annual-meeting/abstracts-archive/the-advantages-of-endostapler-in-securing-the-base-of-appendix-in-laparoscopic-appendectomy/
//   https://www.radiopaedia.org/play/17445/entry/518704/case/61805/freetext/1767?lang=us  (45 mm regular
//       load at the appendix base, thin load on the mesoappendix; single operative note)
//
// Original code, no third-party source adapted.
// Training only, not for clinical use.

using System.Collections.Generic;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Laparoscopic linear cutting stapler (proposed tool ID "stapler"). Press clamps; while clamped on
    /// tissue with a loaded reload, holding the action input for FireHoldSeconds fires: cut:&lt;id&gt; for
    /// each structure in the jaw's cut zone, then the jaw opens and the reload is spent until ResetTool.
    /// Jaw 1 = open, 0 = clamped (stays 0 while firing is armed).
    /// </summary>
    public class LinearStapler : TwoJawInstrument
    {
        // ---- geometry, meters (see header for sources and which values are inferred) ----
        const float JawLength45 = 0.050f;
        const float JawLength60 = 0.065f;
        const float CutLine45 = 0.042f;
        const float CutLine60 = 0.057f;
        const float HeelOffset = 0.003f;      // hinge to the first staple / start of the cut line
        const float HalfGap = 0.00075f;       // closed tissue gap 1.5 mm, centred on the shaft axis
        const float AnvilWidth = 0.008f, AnvilHeight = 0.0035f;
        const float CartridgeWidth = 0.010f, CartridgeHeight = 0.0055f;
        const float SleeveDiameter = 0.012f;  // real shaft; hides the base's 4 mm shaft
        const float NeckLength = 0.030f;

        // ---- clamp / cut zone query ----
        const float ZoneHalfWidth = 0.004f;   // across the anvil width
        const float MinZoneHeight = 0.002f;   // floor, so a re-clamp from a nearly closed jaw still finds tissue
        const float MaxSegmentLength = 0.007f;// along the jaw: 6 segments on 45 mm, 9 on 60 mm
        const float MaxCellHeight = 0.003f;   // vertical slices, so a probe sphere can contain a whole cell
        const float FullyClosedJaw = 0.02f;   // firing is locked until the jaw is this closed

        // ---- contact probe (pose contact and base critical_contact) ----
        const float OpenProbeY = 0.002f;
        const float OpenProbeRadius = 0.007f;
        const float ClampProbeMinRadius = 0.005f;

        public const float DefaultFireHoldSeconds = 0.6f;
        const string HelpHold06 = "LMB/Space: clamp or release. While clamped: hold 0.6 s to fire. Spent: swap tool to reload";
        const string HelpHold = "LMB/Space: clamp or release. While clamped: hold to fire. Spent: swap tool to reload";
        const string HelpInstant = "LMB/Space: clamp or release. While clamped: press again to fire. Spent: swap tool to reload";

        static readonly Color ReloadBlue = new Color(0.2f, 0.4f, 0.9f);   // regular 1.5 mm closed-height load
        static readonly Color SpentStrip = new Color(0.22f, 0.22f, 0.24f);
        static readonly Color SlotDark = new Color(0.05f, 0.05f, 0.06f);
        static readonly Color BandBlack = new Color(0.02f, 0.02f, 0.02f);
        static readonly Color SleeveGrey = new Color(0.75f, 0.76f, 0.78f);
        static readonly Color NeckGrey = new Color(0.35f, 0.36f, 0.38f);
        static readonly Color ArmedOrange = new Color(1f, 0.55f, 0.1f);

        /// <summary>60 mm reload instead of 45 mm. Set before Init; read once when the tool is built.</summary>
        public bool Reload60;
        /// <summary>Firings the handle allows (one common design caps it at 12).</summary>
        public int MaxLoads = 12;
        /// <summary>Hold time to fire while clamped. 0 = the second press fires at once (the literal brief).</summary>
        public float FireHoldSeconds = DefaultFireHoldSeconds;

        public override string ToolId { get { return LibraryIds.Stapler; } }
        public override string DisplayName { get { return "linear stapler"; } }
        public override string ActionHelp
        {
            get
            {
                if (FireHoldSeconds <= 0f) return HelpInstant;
                return Mathf.Approximately(FireHoldSeconds, DefaultFireHoldSeconds) ? HelpHold06 : HelpHold;
            }
        }

        protected override float JawLength { get { return Is60 ? JawLength60 : JawLength45; } }
        protected override float JawOpenAngle { get { return 18f; } }
        protected override float JawSpeed { get { return 3f; } }
        protected override JawInput InputMode { get { return JawInput.Toggle; } }
        protected override bool BothJawsMove { get { return false; } }

        protected override Vector3 ProbeCenter
        {
            get { return _probeClamped ? _clampProbeCenter : new Vector3(0f, OpenProbeY, -JawLength * 0.5f); }
        }
        protected override float ProbeRadius { get { return _probeClamped ? _clampProbeRadius : OpenProbeRadius; } }

        /// <summary>The mounted reload is spent.</summary>
        public bool Fired { get { return _fired; } }
        /// <summary>Unfired reloads left, counting the mounted one while it is unfired.</summary>
        public int LoadsRemaining { get { return Mathf.Max(0, MaxLoads - _firedCount); } }
        /// <summary>Clamped and the fire hold is in progress.</summary>
        public bool Armed { get { return _armed; } }
        /// <summary>0..1 progress of the fire hold (1 while armed in instant mode).</summary>
        public float FireProgress
        {
            get
            {
                if (!_armed) return 0f;
                return FireHoldSeconds > 0f ? Mathf.Clamp01(_hold / FireHoldSeconds) : 1f;
            }
        }

        /// <summary>Refills the handle: no firings used, a fresh reload mounted. For the main session at task start.</summary>
        public void RestockLoads()
        {
            _firedCount = 0;
            _fired = false;
        }

        protected float CutLine { get { return Is60 ? CutLine60 : CutLine45; } }
        bool Is60 { get { return _sizeLatched ? _is60 : Reload60; } }

        bool _sizeLatched, _is60, _sizeWarned;
        bool _fired;
        int _firedCount;
        bool _armed;
        float _hold;
        int _armFrame = -1;
        float _clampJaw = 1f;

        bool _probeClamped;
        Vector3 _clampProbeCenter;
        float _clampProbeRadius = ClampProbeMinRadius;

        // What the jaw closed on, and per entry the first query cell (tool-local) that found it.
        readonly List<AnatomyStructure> _clamp = new List<AnatomyStructure>(8);
        readonly List<Bounds> _clampCell = new List<Bounds>(8);
        readonly List<AnatomyStructure> _zoneNow = new List<AnatomyStructure>(8);
        readonly List<Bounds> _zoneCell = new List<Bounds>(8);
        readonly List<AnatomyStructure> _cutSet = new List<AnatomyStructure>(8);
        readonly List<Bounds> _cutCell = new List<Bounds>(8);
        readonly Collider[] _buf = new Collider[32];

        Renderer _strip;
        bool _stripShowsSpent;
        string _tintContact;
        bool _tintContactCritical;

        // ---------------- input ----------------

        public override void Press()
        {
            if (!Built) return;
            if (!Closed) { SetClosed(true); return; }   // clamp; OnClosedOn records what is in the jaw
            if (_armed) return;
            if (!_fired && LoadsRemaining > 0 && HasClamp())
            {
                _armed = true;
                _hold = 0f;
                _armFrame = Time.frameCount;
                if (FireHoldSeconds <= 0f && Jaw <= FullyClosedJaw) Fire();
                return;
            }
            SetClosed(false); // nothing clamped, or the reload is spent: plain release (grasp mode)
        }

        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            // The base sphere ('between') samples a few mm of a 50 mm jaw, so the clamp set is our own
            // wedge query. It runs now, before the anvil moves: Jaw still holds the opening it closed from.
            _armed = false;
            _hold = 0f;
            _clampJaw = Jaw;
            QueryZone(_clampJaw, _clamp, _clampCell);
            PlaceProbe(_clamp, _clampCell);
            RefreshNow(); // the base registers contact (and critical_contact) for the relocated probe now
        }

        protected override void OnOpened()
        {
            ClearClamp();
        }

        protected override void TickVariant()
        {
            if (_sizeLatched && !_sizeWarned && Reload60 != _is60)
            {
                _sizeWarned = true;
                Debug.LogWarning("[" + ToolId + "] Reload60 changed after Init; ignored. Set it before Init.");
            }

            if (_strip != null && _stripShowsSpent != _fired)
            {
                _stripShowsSpent = _fired;
                _strip.material.color = _fired ? SpentStrip : ReloadBlue;
            }

            if (!_armed) return;
            if (!Closed) { _armed = false; _hold = 0f; return; }

            if (FireHoldSeconds > 0f)
            {
                // A driver may set ActionHeld one frame after Press; the press frame counts as held.
                bool held = ActionHeld || Time.frameCount == _armFrame;
                if (!held)
                {
                    _armed = false; // let go before the hold time: release without firing
                    _hold = 0f;
                    SetClosed(false);
                    return;
                }
                _hold += Time.unscaledDeltaTime;
                if (_hold < FireHoldSeconds) return;
            }

            if (Jaw > FullyClosedJaw) return; // firing trigger locked until fully clamped
            Fire();
        }

        // ---------------- firing ----------------

        void Fire()
        {
            _armed = false;
            _hold = 0f;
            RefreshNow(); // pose as of now (Fire can also run from Press, before LateUpdate)

            // The tool is not held by tissue while clamped: keep only what is still in the cut zone,
            // re-queried with the same wedge it clamped with, at the pose it has now.
            QueryZone(_clampJaw, _zoneNow, _zoneCell);
            _cutSet.Clear();
            _cutCell.Clear();
            for (int i = 0; i < _clamp.Count; i++)
            {
                AnatomyStructure s = _clamp[i];
                if (s == null) continue;
                int k = _zoneNow.IndexOf(s);
                if (k < 0) continue;
                _cutSet.Add(s);
                _cutCell.Add(_zoneCell[k]);
            }
            _zoneNow.Clear();
            _zoneCell.Clear();

            if (_cutSet.Count == 0) { SetClosed(false); return; } // slipped out: no event, reload kept
            for (int i = 0; i < _cutSet.Count; i++)
            {
                if (TooThickToStaple(_cutSet[i]))
                {
                    _cutSet.Clear(); // interlock: refuse, no event, reload kept
                    _cutCell.Clear();
                    SetClosed(false);
                    return;
                }
            }

            // Probe over where the cut-set critical structures are now, then refresh: the base writes
            // critical_contact for any not already in contact BEFORE the cut lines below.
            PlaceProbe(_cutSet, _cutCell);
            RefreshNow();
            _cutCell.Clear();

            SortOrdinal(_cutSet);
            _fired = true;
            _firedCount++;

            // Proposed ID: write nothing until the owner approves "stapler" (see header).
            bool write = Ids.IsValidTool(ToolId);
            for (int i = 0; i < _cutSet.Count; i++)
            {
                AnatomyStructure s = _cutSet[i];
                if (s == null) continue; // a CutMade handler may destroy or split structures
                if (write) LogCut(s);
            }
            _cutSet.Clear();
            SetClosed(false); // knife back, jaw opens; no-op if a handler already reset the tool
        }

        static bool TooThickToStaple(AnatomyStructure s)
        {
            return s.Tissue == "bone" || s.Tissue == "rigid";
        }

        bool HasClamp()
        {
            for (int i = 0; i < _clamp.Count; i++) if (_clamp[i] != null) return true;
            return false;
        }

        void ClearClamp()
        {
            _clamp.Clear();
            _clampCell.Clear();
            _armed = false;
            _hold = 0f;
            _probeClamped = false;
        }

        /// <summary>
        /// Structures whose colliders cross the jaw's cut zone for a jaw opening 'jaw' (0..1), tool-local:
        /// from HeelOffset past the hinge for CutLine (the nose is not cut), across the anvil width, from
        /// the cartridge face up to the anvil face. Split into segments along the jaw and vertical slices,
        /// each one OverlapBox. When 'cells' is given it records, per structure, the first cell that hit it.
        /// Deterministic: cells run in a fixed order; within a cell only membership matters.
        /// </summary>
        void QueryZone(float jaw, List<AnatomyStructure> into, List<Bounds> cells)
        {
            into.Clear();
            if (cells != null) cells.Clear();
            if (!Built) return;

            float length = JawLength;
            float cut = CutLine;
            int segments = Mathf.Max(1, Mathf.CeilToInt(cut / MaxSegmentLength - 0.001f));
            float seg = cut / segments;
            float a = Mathf.Clamp01(jaw) * JawOpenAngle * Mathf.Deg2Rad;
            float sinA = Mathf.Sin(a), cosA = Mathf.Cos(a);
            float bottom = -HalfGap; // cartridge face; the cartridge does not move
            Quaternion rot = transform.rotation;

            for (int i = 0; i < segments; i++)
            {
                float distal = HeelOffset + (i + 1) * seg;               // farthest point of this segment from the hinge
                float top = HalfGap * cosA + distal * sinA;              // anvil face there
                if (top < bottom + MinZoneHeight) top = bottom + MinZoneHeight;
                int slices = Mathf.Max(1, Mathf.CeilToInt((top - bottom) / MaxCellHeight - 0.001f));
                float sliceH = (top - bottom) / slices;
                float z = -length + HeelOffset + (i + 0.5f) * seg;
                Vector3 half = new Vector3(ZoneHalfWidth, sliceH * 0.5f, seg * 0.5f);

                for (int j = 0; j < slices; j++)
                {
                    Vector3 c = new Vector3(0f, bottom + (j + 0.5f) * sliceH, z);
                    int n = Physics.OverlapBoxNonAlloc(transform.TransformPoint(c), half, _buf, rot, ~0,
                                                       QueryTriggerInteraction.Ignore);
                    for (int k = 0; k < n; k++)
                    {
                        Collider col = _buf[k];
                        _buf[k] = null;
                        if (col == null) continue;
                        AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
                        if (s == null || string.IsNullOrEmpty(s.Id) || into.Contains(s)) continue;
                        into.Add(s);
                        if (cells != null) cells.Add(new Bounds(c, half * 2f));
                    }
                }
            }
        }

        /// <summary>
        /// While clamped on something, the contact probe covers the cells holding every critical structure
        /// in 'set' (or, with none, the one with the lowest ID). The sphere contains those cells, so it
        /// touches the same triangles the zone query found and the base registers (and logs) the contact.
        /// 'cells' is parallel to 'set'; entries are non-null (filled this frame).
        /// </summary>
        void PlaceProbe(List<AnatomyStructure> set, List<Bounds> cells)
        {
            _probeClamped = false;
            if (set.Count == 0 || cells.Count != set.Count) return;

            bool anyCritical = false;
            for (int i = 0; i < set.Count; i++) if (set[i].Critical) { anyCritical = true; break; }

            Bounds b = default(Bounds);
            bool have = false;
            if (anyCritical)
            {
                for (int i = 0; i < set.Count; i++)
                {
                    if (!set[i].Critical) continue;
                    if (!have) { b = cells[i]; have = true; }
                    else b.Encapsulate(cells[i]);
                }
            }
            else
            {
                int top = 0;
                for (int i = 1; i < set.Count; i++)
                    if (string.CompareOrdinal(set[i].Id, set[top].Id) < 0) top = i;
                b = cells[top];
                have = true;
            }
            if (!have) return;

            _clampProbeCenter = b.center;
            _clampProbeRadius = Mathf.Max(ClampProbeMinRadius, b.extents.magnitude);
            _probeClamped = true;
        }

        static void SortOrdinal(List<AnatomyStructure> list)
        {
            for (int i = 1; i < list.Count; i++)
            {
                AnatomyStructure x = list[i];
                int j = i - 1;
                while (j >= 0 && string.CompareOrdinal(list[j].Id, x.Id) > 0)
                {
                    list[j + 1] = list[j];
                    j--;
                }
                list[j + 1] = x;
            }
        }

        // ---------------- reset ----------------

        protected override void ResetVariant()
        {
            ClearClamp();
            _armFrame = -1;
            if (_fired && LoadsRemaining > 0) _fired = false; // fresh reload mounted outside the body
        }

        // ---------------- visuals ----------------

        protected override Color Tint(Color normal)
        {
            // Keep the base red warning while on a critical structure. Contact is critical exactly when
            // some touched structure is (the base picks critical first); recheck only when it changes.
            string contact = Contact;
            if (!ReferenceEquals(contact, _tintContact))
            {
                _tintContact = contact;
                _tintContactCritical = false;
                if (contact != null)
                    foreach (AnatomyStructure s in Touching)
                        if (s != null && s.Id == contact) { _tintContactCritical = s.Critical; break; }
            }
            if (_tintContactCritical) return normal;
            if (_armed) return Color.Lerp(normal, ArmedOrange, FireProgress);
            if (_fired && !Closed) return Color.Lerp(normal, Color.gray, 0.5f);
            return normal;
        }

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            if (!_sizeLatched) { _is60 = Reload60; _sizeLatched = true; } // jaw size is fixed from here on
            float length = JawLength;

            if (upper)
            {
                // Anvil: the moving jaw, staple-forming face down at +HalfGap.
                GameObject anvil = MakeTipPart(PrimitiveType.Cube, "Anvil", hinge, color);
                anvil.transform.localScale = new Vector3(AnvilWidth, AnvilHeight, length);
                anvil.transform.localPosition = new Vector3(0f, HalfGap + AnvilHeight * 0.5f, length * 0.5f);
                return;
            }

            // Cartridge: the fixed jaw on the shaft axis, face up at -HalfGap.
            GameObject cart = MakeTipPart(PrimitiveType.Cube, "Cartridge", hinge, color);
            cart.transform.localScale = new Vector3(CartridgeWidth, CartridgeHeight, length);
            cart.transform.localPosition = new Vector3(0f, -HalfGap - CartridgeHeight * 0.5f, length * 0.5f);

            float cut = CutLine;
            float faceY = -HalfGap + 0.00015f;          // 0.05 mm proud of the face, against z-fighting
            float zMid = HeelOffset + cut * 0.5f;

            GameObject strip = MakePart(PrimitiveType.Cube, "ReloadFace", hinge, ReloadBlue);
            strip.transform.localScale = new Vector3(0.006f, 0.0002f, cut);
            strip.transform.localPosition = new Vector3(0f, faceY, zMid);
            _strip = strip.GetComponent<Renderer>();
            _stripShowsSpent = false;

            GameObject slot = MakePart(PrimitiveType.Cube, "KnifeSlot", hinge, SlotDark);
            slot.transform.localScale = new Vector3(0.0006f, 0.0003f, cut);
            slot.transform.localPosition = new Vector3(0f, faceY, zMid);

            // Cut-line end band: the anvil tip must clear the tissue beyond it (appearance not verified).
            GameObject band = MakePart(PrimitiveType.Cube, "CutLineEnd", hinge, BandBlack);
            band.transform.localScale = new Vector3(CartridgeWidth + 0.0002f, CartridgeHeight + 0.0002f, 0.0008f);
            band.transform.localPosition = new Vector3(0f, -HalfGap - CartridgeHeight * 0.5f, HeelOffset + cut);
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // 12 mm sleeve over the base's fixed 4 mm shaft (Cylinder: diameter = scale.x, height = 2 * scale.y).
            GameObject sleeve = MakePart(PrimitiveType.Cylinder, "Sleeve12mm", parent, SleeveGrey);
            sleeve.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            sleeve.transform.localScale = new Vector3(SleeveDiameter, ShaftLength * 0.5f, SleeveDiameter);
            sleeve.transform.localPosition = new Vector3(0f, 0f, -TipLength - ShaftLength * 0.5f);

            // Reload neck, slightly wider and darker so the single-use reload reads as a separate part.
            GameObject neck = MakePart(PrimitiveType.Cylinder, "ReloadNeck", parent, NeckGrey);
            neck.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            neck.transform.localScale = new Vector3(SleeveDiameter + 0.0001f, NeckLength * 0.5f, SleeveDiameter + 0.0001f);
            neck.transform.localPosition = new Vector3(0f, 0f, -TipLength - NeckLength * 0.5f);
        }
    }
}
