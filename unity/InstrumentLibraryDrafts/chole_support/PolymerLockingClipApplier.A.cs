// PolymerLockingClipApplier: 5 mm endoscopic applier for non-absorbable polymer locking ligation clips.
//
// Real instrument (described generically, no brand): each clip has two polymer legs joined by a
// flexible hinge at the proximal end and a latch (hook) at the distal tip; ridges on the inner faces
// resist slipping. The medium-large (ML) clip has a 4.9 mm aperture and is 9.2 mm long closed, and is
// delivered through a 5 mm automatic applier (34-35 cm shaft) that holds 15 clips and has a last-clip
// lockout. In the hand: dissect a window behind the structure, roll the jaws across it, see the locking
// tip beyond the far wall, squeeze fully until the latch snaps, release (the next clip feeds). Tissue in
// the tip or an oversized bundle stops the latch engaging, and an unlocked clip can slip off.
//
// What is modelled (ML clip only): JawLength 9.2 mm = closed clip length. JawOpenAngle 15.5 deg per jaw
// is derived, asin(2.45 / 9.2), so the open tip gap is about 4.9 mm. A closing places a clip only if
//   (a) the structures crossed by the jaw-axis lines fit: 9.2 mm >= measured chord + 2 mm tip clearance,
//   (b) the far side is at least 2 mm short of the tip and the near side is not behind the hinge,
//   (c) no clip on the same structure lies within 2 mm (a clip cannot close over a clip),
//   (d) a clip is loaded, and (e) no bone or rigid tissue is in the jaws.
// The chord is measured by raycasting 5 parallel lines along the jaws against each structure's own
// enabled, non-trigger colliders, so dissection patches (triggers) never count. The seated band for
// a structure of width w is centred at z = -(JawLength + TipClearance) / 2 = -5.6 mm from the tip
// (IdealCrossingZ): a 7.0 mm tube crossing at -5.0 mm is TipNotClear, at -5.6 mm it is accepted.
// Every closing spends a clip, a misfire too. The common_bile_duct (6 mm) stays clippable on purpose:
// clipping it is the classic error and the scorer must see clip_placed:common_bile_duct.
// Limits: no rotation knob (InstrumentBase poses with LookRotation and world up), so no jaw-orientation
// gate either; no partial closure or repositioning before the lock (one digital input); the last-clip
// lockout cannot stop the jaws closing, so an empty applier closes and reports Empty.
//
// Tasks and steps: chole_cvs, steps clip_duct and clip_artery. This class never writes step_complete:
// CholeCvsTask decides those from PlacedClips or the ClipApplied event, counting Logged clips only.
//
// Tool ID: clip_applier (Ids.ClipApplier), already on the AGENTS.md 2.3 list, not proposed. This is a
// VARIANT of the main session's standard ClipApplier with the same ID: register one or the other,
// never both, or two clip_applier pose streams reach the hub.
//
// Action input (LMB or Space on desktop, VR trigger): Hold. Holding closes the jaws (Jaw 1 -> 0 in
// 0.125 s, stays 0 while held); the open-to-closed change fires one clip and the fit decision is made
// at that moment. Holding longer does nothing more. Releasing opens the jaws and feeds the next clip if
// any remain. Press() is not overridden. Note for C: Jaw stays 0 while held, it does not "dip for
// 0.2 s" as chole-cvs-design.md section 5 says; both are inside the 0..1 contract.
//
// Events: clip_placed:<structure_id>, tool clip_applier, one line per enclosed structure per accepted
// closing, in sorted order (critical first, then ordinal ID), only while TelemetryHub.Instance exists
// and a task runs. A clip placed before task_start is still built, recorded with Logged = false.
// critical_contact comes from InstrumentBase only. No cut, drop or step_complete from this class.
// Rejections write nothing; read LastReject and LastRejectReason.
//
// Sources:
//   pipeline/model_cystic.py (case_001 tube radii: duct 2.0, artery 1.25, CBD 3.0 mm)
//   unity/docs/chole-cvs-design.md (MinClipSpacing 2 mm, clip steps, patches are triggers)
//   Clip and applier numbers (ML aperture 4.9 mm, closed length 9.2 mm, 15 clips, lockout): the
//   manufacturer datasheet of a 5 mm automatic ML polymer-clip applier, listed in the surgeon-engineer
//   spec's sources; its URL is not repeated here because it carries brand names. The 2 mm tip
//   clearance is a simulation rule, not a vendor figure.
//
// Training only, not for clinical use.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using SurgSim.Core;
using UnityEngine;

namespace SurgSim.InstrumentLibrary
{
    /// <summary>
    /// Polymer locking clip applier (ML clip, 5 mm automatic applier). Hold input: closing fires one
    /// clip; it locks onto the structures across the jaws only if they fit with tip clearance, are
    /// seated between hinge and tip, and are not on top of an earlier clip. Accepted clips stay on the
    /// structure as primitives without colliders and write clip_placed:&lt;id&gt; while a task runs.
    /// Shares clip_applier with the standard ClipApplier: never register both.
    /// </summary>
    public class PolymerLockingClipApplier : TwoJawInstrument
    {
        public enum RejectReason { None, Empty, NothingBetween, RigidTissue, TooWide, TipNotClear, NotSeated, TooCloseToClip }

        /// <summary>One clip that locked. Arrays are aligned: Structures[i] has StructureIds[i] and LocalCrossings[i].</summary>
        public sealed class PlacedClip
        {
            /// <summary>Clip root under Structure's transform; null once destroyed (reset, case reload).</summary>
            public readonly GameObject Clip;
            /// <summary>Primary structure: critical first, then lowest ordinal ID. The clip is parented to it.</summary>
            public readonly AnatomyStructure Structure;
            /// <summary>Every enclosed structure ID, sorted (critical first, then ordinal).</summary>
            public readonly string[] StructureIds;
            /// <summary>Every enclosed structure, same order as StructureIds.</summary>
            public readonly AnatomyStructure[] Structures;
            /// <summary>Where the jaw axis crossed each structure, in that structure's local space.</summary>
            public readonly Vector3[] LocalCrossings;
            /// <summary>Crossing on the primary structure, in its local space (= LocalCrossings[0]).</summary>
            public readonly Vector3 LocalCrossing;
            /// <summary>Combined chord across the jaws at the closing, meters.</summary>
            public readonly float Width;
            /// <summary>At least one clip_placed line was written for this clip (a task was running).</summary>
            public readonly bool Logged;

            internal PlacedClip(GameObject clip, AnatomyStructure[] structures, string[] ids,
                                Vector3[] crossings, float width, bool logged)
            {
                Clip = clip;
                Structures = structures;
                Structure = structures[0];
                StructureIds = ids;
                LocalCrossings = crossings;
                LocalCrossing = crossings[0];
                Width = width;
                Logged = logged;
            }
        }

        /// <summary>Raised after a clip locked (logged or not), so step logic need not parse telemetry.</summary>
        public static event Action<PolymerLockingClipApplier, PlacedClip> ClipApplied;

        // ---- rules, meters ----
        /// <summary>The far side of the structure must stay this far short of the tip so the latch engages.</summary>
        public float TipClearance = 0.002f;
        /// <summary>Minimum distance to an earlier clip on the same structure (chole-cvs-design.md 2.3).</summary>
        public float MinClipSpacing = 0.002f;
        /// <summary>Clips per load (15: automatic 5 mm ML applier). 0 = unlimited.</summary>
        public int ClipCapacity = 15;
        /// <summary>Apply the position rule (far side clear of the tip, near side not behind the hinge).</summary>
        public bool RequireTipClearance = true;

        // ---- state ----
        public int ClipsPlaced { get; private set; }
        public int ClipsFired { get; private set; }
        /// <summary>Clips left in the applier. 0 when ClipCapacity is 0 (unlimited).</summary>
        public int ClipsRemaining { get { return ClipCapacity > 0 ? (_filled ? _remaining : ClipCapacity) : 0; } }
        public RejectReason LastReject { get; private set; }
        /// <summary>Why the last closing placed no clip; "" after a success.</summary>
        public string LastRejectReason { get; private set; }
        /// <summary>Combined chord across the jaws at the last closing, meters; NaN if nothing was measured.</summary>
        public float LastMeasuredWidth { get; private set; }

        public IReadOnlyList<PlacedClip> PlacedClips
        {
            get { if (_placedView == null) _placedView = _placed.AsReadOnly(); return _placedView; }
        }

        public IEnumerable<GameObject> ClipObjects
        {
            get
            {
                for (int i = 0; i < _placed.Count; i++)
                    if (_placed[i].Clip != null) yield return _placed[i].Clip;
            }
        }

        /// <summary>Widest structure (or bundle) this clip accepts across the jaws, meters (7.2 mm for ML).</summary>
        public float MaxStructureWidth { get { return JawLength - TipClearance; } }
        /// <summary>Tool-local z where a crossing structure is best seated (centre of the allowed band).</summary>
        public float IdealCrossingZ { get { return -(JawLength + TipClearance) * 0.5f; } }

        /// <summary>Clips on a structure (primary or en masse). Step logic should count Logged clips only.</summary>
        public int CountClips(string structureId, bool loggedOnly = true)
        {
            int n = 0;
            for (int i = 0; i < _placed.Count; i++)
            {
                PlacedClip p = _placed[i];
                if (p.Clip == null || (loggedOnly && !p.Logged)) continue;
                for (int j = 0; j < p.StructureIds.Length; j++)
                    if (string.Equals(p.StructureIds[j], structureId, StringComparison.Ordinal)) { n++; break; }
            }
            return n;
        }

        // ---- instrument definition ----
        public override string ToolId { get { return Ids.ClipApplier; } }
        public override string DisplayName { get { return "polymer clip applier"; } }
        public override string ActionHelp { get { return "Hold LMB or Space: close jaws and lock a clip. Release to reload"; } }

        protected override float JawLength { get { return 0.0092f; } }   // ML clip closed length
        protected override float JawOpenAngle { get { return 15.5f; } }  // about 4.9 mm open tip gap (derived)
        protected override float JawSpeed { get { return 8f; } }         // 0.125 s per travel
        protected override JawInput InputMode { get { return JawInput.Hold; } } // squeeze and release
        protected override bool BothJawsMove { get { return true; } }
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.5f * JawLength); } }
        protected override float ProbeRadius { get { return 0.004f; } }

        // ---- geometry, meters ----
        const float JawWidth = 0.0026f, JawThick = 0.0010f, JawCentreY = 0.0012f;
        const float LegWidth = 0.0012f, LegThick = 0.0007f, LegLength = 0.0087f, LegInnerY = 0.00035f;
        const float ClevisDiameter = 0.004f, ClevisLength = 0.003f;
        const float ClipBodyX = 0.0012f, ClipBodyY = 0.0014f;
        const float LatchX = 0.0016f, LatchY = 0.0018f, LatchZ = 0.0010f;
        const float HingeDiameter = 0.0014f;

        // ---- measurement ----
        /// <summary>Margin of the ray origins beyond the tip and behind the hinge, meters.</summary>
        public const float RayMargin = 0.005f;
        /// <summary>Offset of the four outer jaw-axis lines, meters.</summary>
        public const float LineOffset = 0.0008f;
        const float Tolerance = 1e-5f; // 0.01 mm: exact boundary values (6 mm tube at -5 mm) are accepted

        static readonly Vector2[] LineOffsets =
        {
            new Vector2(0f, 0f), new Vector2(LineOffset, 0f), new Vector2(-LineOffset, 0f),
            new Vector2(0f, LineOffset), new Vector2(0f, -LineOffset),
        };

        // Shaft grey from InstrumentBase: the clevis shares the shaft diameter, so coincident faces do not flicker.
        static readonly Color SteelColor = new Color(0.75f, 0.76f, 0.78f);
        static readonly Color PolymerColor = new Color(0.55f, 0.35f, 0.75f); // visual choice, no standard

        struct Measured
        {
            public AnatomyStructure S;
            public float ZNear, ZFar; // tool-local z of the near (hinge) and far (tip) sides
            public bool Fallback;     // no usable collider: width from bounds, no position check
        }

        readonly List<PlacedClip> _placed = new List<PlacedClip>();
        ReadOnlyCollection<PlacedClip> _placedView;
        readonly List<Measured> _measured = new List<Measured>();
        readonly List<Collider> _colAll = new List<Collider>();
        readonly List<Collider> _cols = new List<Collider>();
        GameObject _legUpper, _legLower;
        int _remaining;
        bool _filled;

        public PolymerLockingClipApplier()
        {
            LastRejectReason = "";
            LastMeasuredWidth = float.NaN;
        }

        // ---- visuals ----
        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            float side = upper ? 1f : -1f;
            string prefix = ModelPrefix + (upper ? "_jaw_left" : "_jaw_right");

            GameObject jaw = MakeTipPart(PrimitiveType.Cube, prefix + "_body", hinge, color);
            jaw.transform.localScale = new Vector3(JawWidth, JawThick, JawLength);
            jaw.transform.localPosition = new Vector3(0f, side * JawCentreY, JawLength * 0.5f);

            // Loaded clip leg on the inner face, under the hinge so it opens with the jaw.
            GameObject leg = MakePart(PrimitiveType.Cube, prefix + "_clip_leg", hinge, PolymerColor);
            leg.transform.localScale = new Vector3(LegWidth, LegThick, LegLength);
            leg.transform.localPosition = new Vector3(0f, side * (LegInnerY + LegThick * 0.5f), JawLength * 0.5f);
            if (upper) _legUpper = leg; else _legLower = leg;
            leg.SetActive(LegsShouldShow());
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            GameObject clevis = MakePart(PrimitiveType.Cylinder, ModelPrefix + "_clevis", parent, SteelColor);
            clevis.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            clevis.transform.localScale = new Vector3(ClevisDiameter, ClevisLength * 0.5f, ClevisDiameter);
            clevis.transform.localPosition = new Vector3(0f, 0f, -JawLength - ClevisLength * 0.5f);
        }

        void SetLegsVisible(bool visible)
        {
            if (_legUpper != null && _legUpper.activeSelf != visible) _legUpper.SetActive(visible);
            if (_legLower != null && _legLower.activeSelf != visible) _legLower.SetActive(visible);
        }

        bool LegsShouldShow() { return ClipCapacity <= 0 || ClipsRemaining > 0; }

        void EnsureMagazine()
        {
            if (_filled) return;
            _remaining = Mathf.Max(0, ClipCapacity);
            _filled = true;
        }

        // ---- the closing ----
        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            EnsureMagazine();
            LastReject = RejectReason.None;
            LastRejectReason = "";
            LastMeasuredWidth = float.NaN;

            // 1. Last-clip lockout.
            bool limited = ClipCapacity > 0;
            if (limited && _remaining <= 0)
            {
                Reject(RejectReason.Empty, "applier empty");
                return;
            }

            // 2. Fire: the clip leaves the jaws whether it locks or not.
            ClipsFired++;
            if (limited) _remaining--;
            SetLegsVisible(false);

            // 3. Measure each candidate along the jaw axis.
            _measured.Clear();
            if (between != null)
            {
                Vector3 fwd = transform.forward;
                for (int i = 0; i < between.Count; i++)
                {
                    AnatomyStructure s = between[i];
                    if (s == null || string.IsNullOrEmpty(s.Id) || IndexOf(s) >= 0) continue;
                    CollectColliders(s);
                    var m = new Measured { S = s };
                    if (_cols.Count > 0)
                    {
                        if (!MeasureChord(transform, JawLength, _cols, out m.ZNear, out m.ZFar)) continue; // near, not across
                    }
                    else
                    {
                        float w = BoundsChord(s.WorldBounds, fwd);
                        m.ZNear = -JawLength * 0.5f - w * 0.5f;
                        m.ZFar = -JawLength * 0.5f + w * 0.5f;
                        m.Fallback = true;
                    }
                    _measured.Add(m);
                }
            }

            // 4. Nothing across the jaws.
            if (_measured.Count == 0)
            {
                Reject(RejectReason.NothingBetween, "nothing across the jaws, clip fired empty");
                return;
            }
            SortMeasured();

            // 6 (computed first so the width is shown with any later reason).
            float zNear = float.PositiveInfinity, zFar = float.NegativeInfinity;
            for (int i = 0; i < _measured.Count; i++)
            {
                if (_measured[i].ZNear < zNear) zNear = _measured[i].ZNear;
                if (_measured[i].ZFar > zFar) zFar = _measured[i].ZFar;
            }
            float width = zFar - zNear;
            LastMeasuredWidth = width;

            // 5. Bone or rigid tissue in the jaws.
            for (int i = 0; i < _measured.Count; i++)
            {
                string tissue = _measured[i].S.Tissue;
                if (string.Equals(tissue, "bone", StringComparison.Ordinal) || string.Equals(tissue, "rigid", StringComparison.Ordinal))
                {
                    Reject(RejectReason.RigidTissue, _measured[i].S.Id + " is " + tissue + " tissue: a polymer clip cannot close on it");
                    return;
                }
            }

            // 7. Fit: the locking tip must pass the far side by TipClearance.
            float maxWidth = JawLength - TipClearance;
            if (width > maxWidth + Tolerance)
            {
                Reject(RejectReason.TooWide, JoinIds() + ": " + Mm(width) + " mm across the jaws, this clip takes at most " + Mm(maxWidth) + " mm");
                return;
            }

            // 8. Position: far side clear of the tip, near side in front of the hinge (ray-measured structures only).
            if (RequireTipClearance)
            {
                int farIdx = -1, nearIdx = -1;
                for (int i = 0; i < _measured.Count; i++)
                {
                    if (_measured[i].Fallback) continue;
                    if (farIdx < 0 || _measured[i].ZFar > _measured[farIdx].ZFar) farIdx = i;
                    if (nearIdx < 0 || _measured[i].ZNear < _measured[nearIdx].ZNear) nearIdx = i;
                }
                if (farIdx >= 0 && _measured[farIdx].ZFar > -TipClearance + Tolerance)
                {
                    float gap = -_measured[farIdx].ZFar; // distance of the far side short of the tip
                    string where = gap >= 0f ? Mm(gap) + " mm from the tip" : Mm(-gap) + " mm beyond the tip";
                    Reject(RejectReason.TipNotClear, "locking tip does not clear the far side of " + _measured[farIdx].S.Id
                        + " (far side " + where + ", needs " + Mm(TipClearance) + " mm); advance the jaws");
                    return;
                }
                if (nearIdx >= 0 && _measured[nearIdx].ZNear < -JawLength - Tolerance)
                {
                    Reject(RejectReason.NotSeated, _measured[nearIdx].S.Id + " lies " + Mm(-JawLength - _measured[nearIdx].ZNear)
                        + " mm past the jaw hinge; withdraw the jaws slightly");
                    return;
                }
            }

            // 9. Spacing to earlier clips, per structure, in structure-local space (the gallbladder side moves).
            int count = _measured.Count;
            var structures = new AnatomyStructure[count];
            var ids = new string[count];
            var crossings = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                Measured m = _measured[i];
                Vector3 world = transform.TransformPoint(new Vector3(0f, 0f, (m.ZNear + m.ZFar) * 0.5f));
                Vector3 local = m.S.transform.InverseTransformPoint(world);
                structures[i] = m.S;
                ids[i] = m.S.Id;
                crossings[i] = local;

                float nearest = NearestClipDistance(m.S, local);
                if (nearest < MinClipSpacing - Tolerance)
                {
                    Reject(RejectReason.TooCloseToClip, m.S.Id + ": " + Mm(nearest) + " mm from an earlier clip, needs "
                        + Mm(MinClipSpacing) + " mm (a clip cannot close over a clip)");
                    return;
                }
            }

            // 10. Accept: build the clip on the primary structure, then write one line per enclosed structure.
            AnatomyStructure primary = structures[0];
            GameObject clip = MakeClip(primary, ClipsPlaced + 1);

            int written = 0;
            TelemetryHub hub = TelemetryHub.Instance;
            for (int i = 0; i < count; i++)
            {
                string evt = Ids.ClipPlaced(ids[i]);
                if (!Ids.IsValidEvent(evt))
                {
                    Debug.LogError("[" + ToolId + "] structure ID cannot be used in an event, clip_placed not written: " + ids[i]);
                    continue;
                }
                if (hub != null && hub.TaskRunning)
                {
                    hub.LogEvent(evt, ToolId);
                    written++;
                }
            }

            var placed = new PlacedClip(clip, structures, ids, crossings, width, written > 0);
            _placed.Add(placed);
            ClipsPlaced++;

            Action<PolymerLockingClipApplier, PlacedClip> handler = ClipApplied;
            if (handler != null)
            {
                try { handler(this, placed); }
                catch (Exception e) { Debug.LogException(e); } // a subscriber must not break the tool
            }
        }

        protected override void OnOpened()
        {
            // Automatic applier: the next clip feeds as the handle is released.
            if (LegsShouldShow()) SetLegsVisible(true);
        }

        protected override void ResetVariant()
        {
            for (int i = 0; i < _placed.Count; i++)
            {
                GameObject go = _placed[i].Clip;
                if (go == null) continue; // a case reload may already have destroyed it with its structure
                go.SetActive(false);
                DestroyClip(go);
            }
            _placed.Clear();
            _measured.Clear();
            ClipsPlaced = 0;
            ClipsFired = 0;
            _remaining = Mathf.Max(0, ClipCapacity);
            _filled = true;
            LastReject = RejectReason.None;
            LastRejectReason = "";
            LastMeasuredWidth = float.NaN;
            SetLegsVisible(true);
        }

        // ---- helpers ----
        void Reject(RejectReason reason, string text)
        {
            LastReject = reason;
            LastRejectReason = text;
        }

        int IndexOf(AnatomyStructure s)
        {
            for (int i = 0; i < _measured.Count; i++) if (_measured[i].S == s) return i;
            return -1;
        }

        /// <summary>Enabled, non-trigger colliders that belong to s itself (not to a nested structure).</summary>
        void CollectColliders(AnatomyStructure s)
        {
            _cols.Clear();
            _colAll.Clear();
            s.GetComponentsInChildren(false, _colAll);
            for (int i = 0; i < _colAll.Count; i++)
            {
                Collider c = _colAll[i];
                if (c == null || !c.enabled || c.isTrigger) continue;
                if (c.GetComponentInParent<AnatomyStructure>() != s) continue;
                _cols.Add(c);
            }
            _colAll.Clear();
        }

        /// <summary>Insertion sort, stable: critical first, then ordinal ID (same tiebreak as the base contact).</summary>
        void SortMeasured()
        {
            for (int i = 1; i < _measured.Count; i++)
            {
                Measured key = _measured[i];
                int j = i - 1;
                while (j >= 0 && Before(key.S, _measured[j].S))
                {
                    _measured[j + 1] = _measured[j];
                    j--;
                }
                _measured[j + 1] = key;
            }
        }

        static bool Before(AnatomyStructure a, AnatomyStructure b)
        {
            if (a.Critical != b.Critical) return a.Critical;
            return string.CompareOrdinal(a.Id, b.Id) < 0;
        }

        float NearestClipDistance(AnatomyStructure s, Vector3 local)
        {
            float best = float.PositiveInfinity;
            for (int i = 0; i < _placed.Count; i++)
            {
                PlacedClip p = _placed[i];
                if (p.Clip == null) continue; // removed clips no longer block
                for (int j = 0; j < p.Structures.Length; j++)
                {
                    if (p.Structures[j] != s) continue;
                    float d = Vector3.Distance(p.LocalCrossings[j], local);
                    if (d < best) best = d;
                }
            }
            return best;
        }

        string JoinIds()
        {
            var sb = new System.Text.StringBuilder(64);
            for (int i = 0; i < _measured.Count; i++)
            {
                if (i > 0) sb.Append(" + ");
                sb.Append(_measured[i].S.Id);
            }
            return sb.ToString();
        }

        static string Mm(float meters)
        {
            return (meters * 1000f).ToString("F1", CultureInfo.InvariantCulture);
        }

        static void DestroyClip(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        /// <summary>
        /// Builds the locked clip at the jaw midpoint with the tool's rotation, then parents it to the
        /// structure root (identity transform from CaseLoader). Every part's collider is disabled at once
        /// (MakePart's Destroy is deferred to the end of the frame), so no tool resolves it to the structure.
        /// </summary>
        GameObject MakeClip(AnatomyStructure primary, int number)
        {
            var root = new GameObject("Clip_" + primary.Id + "_" + number.ToString(CultureInfo.InvariantCulture));
            root.transform.SetPositionAndRotation(transform.TransformPoint(new Vector3(0f, 0f, -JawLength * 0.5f)), transform.rotation);

            AddClipPart(PrimitiveType.Cube, "clip_body", root.transform,
                        new Vector3(ClipBodyX, ClipBodyY, JawLength), Vector3.zero);
            AddClipPart(PrimitiveType.Cube, "clip_latch", root.transform,
                        new Vector3(LatchX, LatchY, LatchZ), new Vector3(0f, 0f, JawLength * 0.5f - LatchZ * 0.5f));
            AddClipPart(PrimitiveType.Sphere, "clip_hinge", root.transform,
                        new Vector3(HingeDiameter, HingeDiameter, HingeDiameter), new Vector3(0f, 0f, -JawLength * 0.5f));

            Vector3 ls = primary.transform.lossyScale;
            if (Mathf.Abs(ls.x - 1f) > 0.01f || Mathf.Abs(ls.y - 1f) > 0.01f || Mathf.Abs(ls.z - 1f) > 0.01f)
                Debug.LogWarning("[" + ToolId + "] clip parent " + primary.Id + " has scale " + ls.ToString("F3")
                                 + "; the clip may shear. Clips belong on the structure root (identity transform).");

            root.transform.SetParent(primary.transform, true);
            return root;
        }

        void AddClipPart(PrimitiveType type, string partName, Transform parent, Vector3 scale, Vector3 localPos)
        {
            GameObject part = MakePart(type, partName, parent, PolymerColor);
            Collider col = part.GetComponent<Collider>(); // still present: MakePart's Destroy runs at end of frame
            if (col != null) col.enabled = false;         // out of every query from now on
            part.transform.localScale = scale;
            part.transform.localPosition = localPos;
        }

        // ---- pure measurement, callable from EditMode tests ----

        /// <summary>
        /// Chord of one structure along the jaws. Casts 5 lines parallel to the tool's +Z, at local XY
        /// offsets (0,0), (+-LineOffset,0), (0,+-LineOffset). Per line, a front ray starts RayMargin beyond
        /// the tip and runs toward the hinge, a back ray starts RayMargin behind the hinge and runs toward
        /// the tip; each takes the nearest Collider.Raycast hit over the given colliders (null, disabled
        /// and trigger colliders are skipped). A line is valid when both rays hit and the far hit is not
        /// behind the near hit. Returns false (zNear = zFar = NaN) when no line is valid. zNear is the
        /// minimum near-side z, zFar the maximum far-side z, both tool-local (tip at 0, hinge at
        /// -jawLength). Raycasts hit front faces only, so origins must be outside the meshes. The caller
        /// must have synced transforms (Physics.SyncTransforms) if anything moved this frame.
        /// </summary>
        public static bool MeasureChord(Transform tool, float jawLength, IList<Collider> colliders, out float zNear, out float zFar)
        {
            zNear = float.NaN;
            zFar = float.NaN;
            if (tool == null || colliders == null || colliders.Count == 0) return false;

            Vector3 fwd = tool.forward;
            float maxDist = 2f * RayMargin + jawLength;
            float near = float.PositiveInfinity, far = float.NegativeInfinity;
            bool any = false;
            for (int l = 0; l < LineOffsets.Length; l++)
            {
                Vector2 o = LineOffsets[l];
                var front = new Ray(tool.TransformPoint(new Vector3(o.x, o.y, RayMargin)), -fwd);
                var back = new Ray(tool.TransformPoint(new Vector3(o.x, o.y, -jawLength - RayMargin)), fwd);
                float zf, zb;
                if (!NearestHitZ(tool, front, maxDist, colliders, out zf)) continue;
                if (!NearestHitZ(tool, back, maxDist, colliders, out zb)) continue;
                if (zf < zb) continue;
                if (zb < near) near = zb;
                if (zf > far) far = zf;
                any = true;
            }
            if (!any) return false;
            zNear = near;
            zFar = far;
            return true;
        }

        static bool NearestHitZ(Transform tool, Ray ray, float maxDist, IList<Collider> colliders, out float z)
        {
            float best = float.PositiveInfinity;
            Vector3 point = Vector3.zero;
            bool hit = false;
            for (int i = 0; i < colliders.Count; i++)
            {
                Collider c = colliders[i];
                if (c == null || !c.enabled || c.isTrigger) continue;
                RaycastHit h;
                if (c.Raycast(ray, out h, maxDist) && h.distance < best)
                {
                    best = h.distance;
                    point = h.point;
                    hit = true;
                }
            }
            z = hit ? tool.InverseTransformPoint(point).z : 0f;
            return hit;
        }

        /// <summary>
        /// Fallback chord for a structure with no usable collider: the world-axis bounds projected on the
        /// jaw axis, 2 * sum_i |extents_i * forward_i|. Stale after retraction and generous when oblique.
        /// </summary>
        public static float BoundsChord(Bounds worldBounds, Vector3 forward)
        {
            Vector3 e = worldBounds.extents;
            return 2f * (Mathf.Abs(e.x * forward.x) + Mathf.Abs(e.y * forward.y) + Mathf.Abs(e.z * forward.z));
        }
    }
}
