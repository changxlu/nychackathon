// PolymerLockingClipApplier: 5 mm endoscopic applier for non-absorbable polymer locking ligation clips.
//
// Real instrument (described generically, no brand): a 5 mm, 34-35 cm applier (45 cm long version)
// that delivers ML-size polymer clips: two legs joined by a flexible hinge at the proximal end, a
// latch at the distal tip, ridges on the inner faces. ML clip: aperture 4.9 mm, closed length
// 9.2 mm; the automatic applier holds 15 clips. The surgeon dissects a window behind the structure,
// sees the hooked tip beyond the far wall, then squeezes fully: the latch snaps shut. Tissue in the
// tip or an oversized bundle stops the latch from engaging. This class reduces that to one rule:
// the clip locks only if the structure's chord across the jaws plus TipClearance (2 mm) fits in the
// 9.2 mm jaw, so the widest structure an ML clip takes here is 7.2 mm.
//
// Tasks and steps: chole_cvs, steps clip_duct and clip_artery (CholeCvsTask decides those from
// PlacedClips or ClipApplied, counting only Logged clips). On case_001 (tube diameters from
// pipeline/model_cystic.py): cystic_artery 2.5 mm, cystic_duct 4 mm and common_bile_duct 6 mm all
// fit when the jaws cross them squarely. The CBD must stay clippable so the scorer can flag
// clip_placed:common_bile_duct (the classic error). The gallbladder or liver body is TooWide.
//
// Tool ID: clip_applier (Ids.ClipApplier), an EXISTING ID on the AGENTS.md 2.3 list, not proposed.
// This is a variant of the main session's standard ClipApplier and shares its ID: register one or
// the other, never both (TelemetryHub refuses a second clip_applier and its pose stream).
//
// Action input (LMB or Space on desktop, VR trigger): Hold, matching squeeze and release. Holding
// closes the jaws; the open-to-closed change fires exactly one clip and the fit, position and
// spacing decision is made at that moment. Holding longer does nothing more. Releasing opens the
// jaws and the next clip appears in them if any remain. Press() is not overridden.
// Jaw (pose lines): 1 open, 0 closed; it stays 0 while held and travels in 0.125 s. This differs
// from chole-cvs-design.md section 5 ("1, dips to 0 for 0.2 s"); both are inside Contract 2.
//
// Events: clip_placed:<structure_id>, tool clip_applier, written when a closing is accepted, one
// line per enclosed structure in sorted order (critical first, then ordinal ID), only while
// TelemetryHub.Instance != null && TaskRunning && Ids.IsValidEvent. A clip placed before
// task_start is still built but recorded with Logged = false. critical_contact:<structure_id> is
// written only by InstrumentBase. Nothing else: no cut (a polymer clip does not divide), no drop,
// no step_complete. A rejected closing writes nothing and only sets LastReject / LastRejectReason.
//
// Limits: no roll input (the base pose uses LookRotation with world up), so the jaws cannot be
// rotated round the shaft and there is deliberately no jaw-orientation gate. Jaw width and
// thickness, leg, latch and hinge sizes are visual estimates; JawOpenAngle 15.5 deg is derived
// from the 4.9 mm aperture (asin(2.45 / 9.2)), not published.
//
// Sources (vendor pages for one clip family, cited for the dimensions only):
//   https://www.teleflex.com/usa/en/product-areas/surgical/ligation-solutions/weck-polymer-ligation/SU_LIG_Weck-AE5_DS_MC-001257.pdf
//     (ML clip aperture 4.9 mm, closed length 9.2 mm, distal lock, 15 clips, 5 mm x 35 cm shaft)
//   https://www.teleflex.com/usa/en/product-areas/surgical/ligation-solutions/weck-polymer-ligation/
//     (sizes M, ML, L, XL; hinge allows repositioning before lock; ML on a 5 mm platform)
//   Repo: pipeline/model_cystic.py (case_001 tube radii) and unity/docs/chole-cvs-design.md.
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
    /// Polymer locking clip applier (ML clip, 9.2 mm jaw), tool ID clip_applier. Hold input: each
    /// closing fires one clip, which locks only when the structures across the jaws fit
    /// (JawLength >= chord + TipClearance), sit between hinge and tip, and are not already clipped
    /// within MinClipSpacing. A locked clip is a small primitive parented to the structure root.
    /// Variant of the standard ClipApplier: never register both.
    /// </summary>
    public class PolymerLockingClipApplier : TwoJawInstrument
    {
        public enum RejectReason { None, Empty, NothingBetween, RigidTissue, TooWide, TipNotClear, NotSeated, TooCloseToClip }

        /// <summary>One locked clip. Arrays are parallel, in sorted order (critical first, then ordinal ID).</summary>
        public sealed class PlacedClip
        {
            /// <summary>Clip root, parented to Structure's root transform. Null once destroyed.</summary>
            public GameObject Clip;
            /// <summary>Primary structure (critical first, then lowest ID); the clip's parent.</summary>
            public AnatomyStructure Structure;
            public string[] StructureIds;
            /// <summary>Jaw-axis crossing in the primary structure's local space.</summary>
            public Vector3 LocalCrossing;
            /// <summary>Chord across the jaws over all enclosed structures, meters.</summary>
            public float Width;
            /// <summary>True when at least one clip_placed line was written for this clip.</summary>
            public bool Logged;
            /// <summary>Every enclosed structure, parallel to StructureIds.</summary>
            public AnatomyStructure[] Structures;
            /// <summary>Crossing per enclosed structure, in that structure's local space.</summary>
            public Vector3[] LocalCrossings;
        }

        /// <summary>Raised after a clip locked (whether or not a line was written; see PlacedClip.Logged).</summary>
        public static event Action<PolymerLockingClipApplier, PlacedClip> ClipApplied;

        /// <summary>ML clip closed length, meters (confirmed).</summary>
        public const float ClipLength = 0.0092f;
        /// <summary>Ray origins start this far outside the jaw span, meters.</summary>
        public const float RayMargin = 0.005f;
        /// <summary>Offset of the four outer measuring lines from the jaw axis, meters.</summary>
        public const float LineOffset = 0.0008f;

        /// <summary>Space the locking tip needs beyond the far side of the structure, meters.</summary>
        public float TipClearance = 0.002f;
        /// <summary>A clip cannot close within this distance of another on the same structure, meters.</summary>
        public float MinClipSpacing = 0.002f;
        /// <summary>Clips per load; 0 = unlimited. Takes effect at Init and on ResetTool.</summary>
        public int ClipCapacity = 15;
        /// <summary>Require the far side 2 mm short of the tip and the near side in front of the hinge.</summary>
        public bool RequireTipClearance = true;

        static readonly Color PolymerColor = new Color(0.55f, 0.35f, 0.75f);
        static readonly Color ClevisColor = new Color(0.62f, 0.63f, 0.66f);
        static readonly Vector2[] LineOffsets =
        {
            new Vector2(0f, 0f),
            new Vector2(LineOffset, 0f), new Vector2(-LineOffset, 0f),
            new Vector2(0f, LineOffset), new Vector2(0f, -LineOffset),
        };

        public override string ToolId { get { return Ids.ClipApplier; } }
        public override string DisplayName { get { return "polymer clip applier"; } }
        public override string ActionHelp { get { return "Hold LMB or Space: close jaws and lock a clip. Release to reload"; } }

        protected override float JawLength { get { return ClipLength; } }
        protected override float JawOpenAngle { get { return 15.5f; } }
        protected override JawInput InputMode { get { return JawInput.Hold; } }
        protected override bool BothJawsMove { get { return true; } }
        protected override Vector3 ProbeCenter { get { return new Vector3(0f, 0f, -0.5f * JawLength); } }
        protected override float ProbeRadius { get { return 0.004f; } }

        /// <summary>Clips that locked on a structure since the last reset.</summary>
        public int ClipsPlaced { get { return _clipsPlaced; } }
        /// <summary>Closings that spent a clip (locked or not) since the last reset.</summary>
        public int ClipsFired { get { return _clipsFired; } }
        /// <summary>Clips left in the applier; -1 when ClipCapacity is 0 (unlimited).</summary>
        public int ClipsRemaining { get { return ClipCapacity > 0 ? _remaining : -1; } }
        public RejectReason LastReject { get { return _lastReject; } }
        /// <summary>Why the last closing placed nothing; "" after a success or before any closing.</summary>
        public string LastRejectReason { get { return _lastRejectReason; } }
        /// <summary>Chord across the jaws at the last closing, meters; NaN when nothing was measured.</summary>
        public float LastMeasuredWidth { get { return _lastWidth; } }

        public IReadOnlyList<PlacedClip> PlacedClips
        {
            get { if (_placedView == null) _placedView = _placed.AsReadOnly(); return _placedView; }
        }

        /// <summary>Clip roots still alive.</summary>
        public IEnumerable<GameObject> ClipObjects
        {
            get
            {
                for (int i = 0; i < _placed.Count; i++)
                    if (_placed[i] != null && _placed[i].Clip != null) yield return _placed[i].Clip;
            }
        }

        struct Measured
        {
            public AnatomyStructure S;
            public float Near;       // tool-local z of the side nearest the hinge
            public float Far;        // tool-local z of the side nearest the tip
            public bool HasPosition; // false for the bounds fallback
        }

        readonly List<PlacedClip> _placed = new List<PlacedClip>();
        ReadOnlyCollection<PlacedClip> _placedView;
        readonly List<Measured> _measured = new List<Measured>(8);
        readonly List<Collider> _rawColliders = new List<Collider>(16);
        readonly List<Collider> _colliders = new List<Collider>(16);
        GameObject _legUpper, _legLower;
        Material _clipMaterial;
        int _clipsPlaced, _clipsFired, _remaining;
        RejectReason _lastReject = RejectReason.None;
        string _lastRejectReason = "";
        float _lastWidth = float.NaN;

        // ---- working end ----

        protected override void BuildJaw(Transform hinge, bool upper, Color color)
        {
            float side = upper ? 1f : -1f;
            GameObject jaw = MakeTipPart(PrimitiveType.Cube, upper ? "JawUpper" : "JawLower", hinge, color);
            jaw.transform.localScale = new Vector3(0.0026f, 0.0010f, JawLength);
            jaw.transform.localPosition = new Vector3(0f, side * 0.0012f, JawLength * 0.5f);

            // Loaded clip leg on the jaw's inner face (inner face at y = +-0.35 mm), opens with the jaw.
            GameObject leg = MakePart(PrimitiveType.Cube, upper ? "ClipLegUpper" : "ClipLegLower", hinge, PolymerColor);
            leg.transform.localScale = new Vector3(0.0012f, 0.0007f, 0.0087f);
            leg.transform.localPosition = new Vector3(0f, side * 0.0007f, JawLength * 0.5f);
            if (upper) _legUpper = leg; else _legLower = leg;
        }

        protected override void BuildExtras(Transform parent, Color color)
        {
            // Clevis behind the hinge. 4.2 mm rather than 4.0 so it does not z-fight the 4 mm shaft.
            GameObject clevis = MakePart(PrimitiveType.Cylinder, "Clevis", parent, ClevisColor);
            clevis.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            clevis.transform.localScale = new Vector3(0.0042f, 0.0015f, 0.0042f); // Unity cylinder is 2 units tall
            clevis.transform.localPosition = new Vector3(0f, 0f, -JawLength - 0.0015f);

            _remaining = ClipCapacity > 0 ? ClipCapacity : 0; // loaded at Init
        }

        // ---- firing ----

        protected override void OnClosedOn(List<AnatomyStructure> between)
        {
            _lastReject = RejectReason.None;
            _lastRejectReason = "";
            _lastWidth = float.NaN;

            // 1. Lockout when empty.
            if (ClipCapacity > 0 && _remaining <= 0) { Reject(RejectReason.Empty, "applier empty"); return; }

            // 2. The clip leaves the jaws whether it locks or not.
            _clipsFired++;
            if (ClipCapacity > 0) _remaining--;
            SetLegs(false);

            // 3. Measure each candidate along the jaw axis; keep only those the jaw lines cross.
            _measured.Clear();
            if (between != null)
            {
                for (int i = 0; i < between.Count; i++)
                {
                    AnatomyStructure s = between[i];
                    if (s == null) continue;
                    Measured m;
                    if (MeasureStructure(s, out m)) InsertSorted(m);
                }
            }

            // 4. Nothing across the jaws.
            if (_measured.Count == 0)
            {
                Reject(RejectReason.NothingBetween, "nothing across the jaws, clip fired empty");
                return;
            }

            // 5. Bone or rigid tissue.
            for (int i = 0; i < _measured.Count; i++)
            {
                if (IsRigid(_measured[i].S))
                {
                    Reject(RejectReason.RigidTissue, _measured[i].S.Id + " is bone or rigid tissue, a clip cannot close on it");
                    return;
                }
            }

            // 6. Span over everything in the jaws (en-masse clipping is allowed if it fits).
            float near = float.PositiveInfinity, far = float.NegativeInfinity;
            for (int i = 0; i < _measured.Count; i++)
            {
                if (_measured[i].Near < near) near = _measured[i].Near;
                if (_measured[i].Far > far) far = _measured[i].Far;
            }
            float width = far - near;
            _lastWidth = width;

            // 7. Fit: the locking tip must clear the far side.
            if (JawLength < width + TipClearance)
            {
                Reject(RejectReason.TooWide, JoinIds() + ": " + Mm(width) + " mm across the jaws, this clip takes at most "
                    + Mm(JawLength - TipClearance) + " mm");
                return;
            }

            // 8. Position: far side short of the tip by TipClearance, near side in front of the hinge.
            if (RequireTipClearance)
            {
                int farIdx = -1, nearIdx = -1;
                for (int i = 0; i < _measured.Count; i++)
                {
                    if (!_measured[i].HasPosition) continue;
                    if (farIdx < 0 || _measured[i].Far > _measured[farIdx].Far) farIdx = i;
                    if (nearIdx < 0 || _measured[i].Near < _measured[nearIdx].Near) nearIdx = i;
                }
                if (farIdx >= 0 && _measured[farIdx].Far > -TipClearance)
                {
                    Reject(RejectReason.TipNotClear, "locking tip does not clear the far side of " + _measured[farIdx].S.Id + "; advance the jaws");
                    return;
                }
                if (nearIdx >= 0 && _measured[nearIdx].Near < -JawLength)
                {
                    Reject(RejectReason.NotSeated, _measured[nearIdx].S.Id + " lies past the jaw hinge");
                    return;
                }
            }

            // 9. Spacing, per enclosed structure, against clips already on it (structure-local, so
            // a structure that moved under retraction keeps its clip positions).
            int n = _measured.Count;
            var worldCrossings = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Measured m = _measured[i];
                worldCrossings[i] = transform.TransformPoint(new Vector3(0f, 0f, 0.5f * (m.Near + m.Far)));
                if (TooCloseToExistingClip(m.S, worldCrossings[i]))
                {
                    Reject(RejectReason.TooCloseToClip, m.S.Id + " already has a clip within " + Mm(MinClipSpacing)
                        + " mm here, a clip cannot close over a clip");
                    return;
                }
            }

            // 10. Accept.
            AnatomyStructure primary = _measured[0].S;
            var clip = new PlacedClip
            {
                Structure = primary,
                Width = width,
                StructureIds = new string[n],
                Structures = new AnatomyStructure[n],
                LocalCrossings = new Vector3[n],
            };
            for (int i = 0; i < n; i++)
            {
                AnatomyStructure s = _measured[i].S;
                clip.StructureIds[i] = s.Id;
                clip.Structures[i] = s;
                clip.LocalCrossings[i] = s.transform.InverseTransformPoint(worldCrossings[i]);
            }
            clip.LocalCrossing = clip.LocalCrossings[0];
            _clipsPlaced++;
            clip.Clip = MakeClip(primary, transform);
            _placed.Add(clip);

            TelemetryHub hub = TelemetryHub.Instance;
            bool running = hub != null && hub.TaskRunning;
            bool logged = false;
            for (int i = 0; i < n; i++)
            {
                string evt = Ids.ClipPlaced(clip.StructureIds[i]);
                if (!Ids.IsValidEvent(evt))
                {
                    Debug.LogError("[" + ToolId + "] structure ID cannot be used in an event, clip_placed not written: " + clip.StructureIds[i]);
                    continue;
                }
                if (!running) continue;
                hub.LogEvent(evt, ToolId);
                logged = true;
            }
            clip.Logged = logged;

            Action<PolymerLockingClipApplier, PlacedClip> handler = ClipApplied;
            if (handler != null) handler(this, clip);
        }

        protected override void OnOpened()
        {
            if (ClipCapacity <= 0 || _remaining > 0) SetLegs(true); // auto-feed the next clip
        }

        protected override void ResetVariant()
        {
            for (int i = 0; i < _placed.Count; i++)
            {
                PlacedClip p = _placed[i];
                if (p == null || p.Clip == null) continue; // a case reload may have destroyed it with its parent
                p.Clip.SetActive(false);
                Kill(p.Clip);
                p.Clip = null;
            }
            _placed.Clear();
            _clipsPlaced = 0;
            _clipsFired = 0;
            _remaining = ClipCapacity > 0 ? ClipCapacity : 0;
            _lastReject = RejectReason.None;
            _lastRejectReason = "";
            _lastWidth = float.NaN;
            SetLegs(true);
        }

        // ---- measurement ----

        /// <summary>
        /// Chord of one structure along the jaw axis. Five lines parallel to the tool's local Z, at
        /// XY offsets (0,0), (+-LineOffset,0), (0,+-LineOffset). Per line a front ray from local
        /// z = +RayMargin toward the hinge and a back ray from z = -jawLength - RayMargin toward the
        /// tip, both 2 * RayMargin + jawLength long, nearest Collider.Raycast hit over the given
        /// colliders (disabled and trigger colliders skipped). A line counts when both rays hit and
        /// the front hit is not behind the back hit. zNear = min back z, zFar = max front z, in tool
        /// space. False (and NaN outputs) when no line counts. Pure apart from physics queries: call
        /// Physics.SyncTransforms first if transforms moved this frame. No allocations.
        /// </summary>
        public static bool MeasureChord(Transform tool, float jawLength, IList<Collider> colliders, out float zNear, out float zFar)
        {
            zNear = float.NaN;
            zFar = float.NaN;
            if (tool == null || colliders == null || colliders.Count == 0) return false;

            Vector3 forward = tool.forward;
            float maxDistance = 2f * RayMargin + jawLength;
            float near = float.PositiveInfinity, far = float.NegativeInfinity;
            bool any = false;
            for (int l = 0; l < LineOffsets.Length; l++)
            {
                Vector2 o = LineOffsets[l];
                var front = new Ray(tool.TransformPoint(new Vector3(o.x, o.y, RayMargin)), -forward);
                var back = new Ray(tool.TransformPoint(new Vector3(o.x, o.y, -jawLength - RayMargin)), forward);
                Vector3 frontHit, backHit;
                if (!NearestHit(front, maxDistance, colliders, out frontHit)) continue;
                if (!NearestHit(back, maxDistance, colliders, out backHit)) continue;
                float zFront = tool.InverseTransformPoint(frontHit).z;
                float zBack = tool.InverseTransformPoint(backHit).z;
                if (zFront < zBack) continue;
                if (zBack < near) near = zBack;
                if (zFront > far) far = zFront;
                any = true;
            }
            if (!any) return false;
            zNear = near;
            zFar = far;
            return true;
        }

        static bool NearestHit(Ray ray, float maxDistance, IList<Collider> colliders, out Vector3 point)
        {
            point = Vector3.zero;
            float best = float.PositiveInfinity;
            bool hit = false;
            for (int i = 0; i < colliders.Count; i++)
            {
                Collider c = colliders[i];
                if (c == null || !c.enabled || c.isTrigger) continue;
                RaycastHit h;
                if (c.Raycast(ray, out h, maxDistance) && h.distance < best)
                {
                    best = h.distance;
                    point = h.point;
                    hit = true;
                }
            }
            return hit;
        }

        bool MeasureStructure(AnatomyStructure s, out Measured m)
        {
            m = new Measured { S = s };

            // The structure's own enabled, solid colliders. Dissection patches (triggers) and
            // colliders of any nested structure do not count. Rebuilt each closing, never stale.
            _rawColliders.Clear();
            _colliders.Clear();
            s.GetComponentsInChildren(false, _rawColliders);
            for (int i = 0; i < _rawColliders.Count; i++)
            {
                Collider c = _rawColliders[i];
                if (c == null || !c.enabled || c.isTrigger) continue;
                if (c.GetComponentInParent<AnatomyStructure>() != s) continue;
                _colliders.Add(c);
            }
            _rawColliders.Clear();

            if (_colliders.Count == 0)
            {
                // Fallback for a structure with no usable collider: world-axis bounds projected on the
                // jaw axis, centred on the jaws, position unknown (skipped by the position rule).
                Vector3 e = s.WorldBounds.extents;
                if (e.sqrMagnitude <= 0f) return false;
                Vector3 f = transform.forward;
                float w = 2f * (Mathf.Abs(e.x * f.x) + Mathf.Abs(e.y * f.y) + Mathf.Abs(e.z * f.z));
                float mid = -0.5f * JawLength;
                m.Near = mid - 0.5f * w;
                m.Far = mid + 0.5f * w;
                m.HasPosition = false;
                return true;
            }

            float zNear, zFar;
            bool ok = MeasureChord(transform, JawLength, _colliders, out zNear, out zFar);
            _colliders.Clear();
            if (!ok) return false; // in the probe but not across the jaws
            m.Near = zNear;
            m.Far = zFar;
            m.HasPosition = true;
            return true;
        }

        bool TooCloseToExistingClip(AnatomyStructure s, Vector3 worldCrossing)
        {
            for (int i = 0; i < _placed.Count; i++)
            {
                PlacedClip p = _placed[i];
                if (p == null || p.Clip == null || p.Structures == null) continue;
                for (int j = 0; j < p.Structures.Length; j++)
                {
                    if (p.Structures[j] != s) continue;
                    Vector3 old = s.transform.TransformPoint(p.LocalCrossings[j]);
                    if (Vector3.Distance(old, worldCrossing) < MinClipSpacing) return true;
                }
            }
            return false;
        }

        // Critical first, then ordinal ID (the base contact tiebreak); instance ID only for equal IDs.
        static int Order(AnatomyStructure a, AnatomyStructure b)
        {
            if (a.Critical != b.Critical) return a.Critical ? -1 : 1;
            int c = string.CompareOrdinal(a.Id, b.Id);
            return c != 0 ? c : a.GetInstanceID().CompareTo(b.GetInstanceID());
        }

        void InsertSorted(Measured m)
        {
            int i = _measured.Count;
            _measured.Add(m);
            while (i > 0 && Order(_measured[i - 1].S, m.S) > 0)
            {
                _measured[i] = _measured[i - 1];
                i--;
            }
            _measured[i] = m;
        }

        static bool IsRigid(AnatomyStructure s)
        {
            return s.Tissue == "bone" || s.Tissue == "rigid";
        }

        string JoinIds()
        {
            string ids = "";
            for (int i = 0; i < _measured.Count; i++) ids += (i > 0 ? " + " : "") + _measured[i].S.Id;
            return ids;
        }

        static string Mm(float meters)
        {
            return (meters * 1000f).ToString("F1", CultureInfo.InvariantCulture);
        }

        void Reject(RejectReason reason, string why)
        {
            _lastReject = reason;
            _lastRejectReason = why;
        }

        void SetLegs(bool on)
        {
            if (_legUpper != null && _legUpper.activeSelf != on) _legUpper.SetActive(on);
            if (_legLower != null && _legLower.activeSelf != on) _legLower.SetActive(on);
        }

        // ---- placed clip ----

        /// <summary>
        /// Clip root at the jaw midpoint with the tool's rotation, three primitives, no colliders,
        /// parented to the structure root (identity transform from CaseLoader).
        /// </summary>
        GameObject MakeClip(AnatomyStructure primary, Transform tool)
        {
            var root = new GameObject("Clip_" + primary.Id + "_" + _clipsPlaced.ToString(CultureInfo.InvariantCulture));
            root.transform.SetPositionAndRotation(tool.TransformPoint(new Vector3(0f, 0f, -0.5f * JawLength)), tool.rotation);

            MakeClipPart(PrimitiveType.Cube, "Body", root.transform,
                new Vector3(0.0012f, 0.0014f, JawLength), Vector3.zero);
            MakeClipPart(PrimitiveType.Cube, "Latch", root.transform,
                new Vector3(0.0016f, 0.0018f, 0.0010f), new Vector3(0f, 0f, 0.5f * JawLength - 0.0005f));
            MakeClipPart(PrimitiveType.Sphere, "Hinge", root.transform,
                new Vector3(0.0014f, 0.0014f, 0.0014f), new Vector3(0f, 0f, -0.5f * JawLength));

            Vector3 ls = primary.transform.lossyScale;
            if (Mathf.Abs(ls.x - 1f) > 0.01f || Mathf.Abs(ls.y - 1f) > 0.01f || Mathf.Abs(ls.z - 1f) > 0.01f)
                Debug.LogWarning("[" + ToolId + "] structure '" + primary.Id + "' is scaled " + ls + "; its clip may look sheared.");

            root.transform.SetParent(primary.transform, true);
            return root;
        }

        void MakeClipPart(PrimitiveType type, string partName, Transform parent, Vector3 scale, Vector3 localPosition)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = partName;
            // Disable at once: Destroy is deferred, and a live clip collider under a structure root
            // would give every tool false contact (and false critical_contact) this frame.
            Collider col = go.GetComponent<Collider>();
            if (col != null) { col.enabled = false; Kill(col); }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = scale;

            Renderer r = go.GetComponent<Renderer>();
            if (r != null)
            {
                if (_clipMaterial == null)
                {
                    _clipMaterial = new Material(r.sharedMaterial);
                    _clipMaterial.color = PolymerColor;
                }
                r.sharedMaterial = _clipMaterial; // one shared material for every clip, no per-part leak
            }
        }

        static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }
    }
}
