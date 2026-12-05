using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Keeps an instrument out of solid things instead of letting it pass through.
    ///
    /// Tip: each frame the tip's move from where it was last placed to where input wants it is swept
    /// as a 1 mm sphere (SphereCast). At the first solid surface the tip stops 0.3 mm short, and what
    /// is left of the move slides along that surface (at most two slides). Solid for the tip: anatomy
    /// that is not a tube and not the structure the grasper holds, and fixed props with no Rigidbody
    /// (peg board, pegs, table); an organ made of CapsuleColliders (the gallbladder) only CapsuleGiveM
    /// inside its capsules. Not solid for the tip: tubes (jaws, clips and scissors straddle them)
    /// and loose objects (rings: the jaws must reach around them).
    ///
    /// Shaft: the part from behind the working end back toward the port is a 2.5 mm capsule (against
    /// anatomy the first ShaftGiveM behind the working end may press in, as tissue gives). If the
    /// new tip would put it inside anything solid, the tip goes only as far along its move as keeps
    /// the shaft clear (bisection), then tries each axis of the rest of the move on its own (a slide).
    /// Solid for the shaft: all of the above (capsule organs shrunk by CapsuleGiveM) plus loose objects, except what this tool holds and an organ
    /// drawn see-through for the view (ContextOrganClearance; the tip still stops on it).
    ///
    /// The tool writes the result back to TargetPosition, so input pushing into a surface does not
    /// build up a hidden offset.
    ///
    /// Not checked, the tool goes straight to its target: the first placement of a tool, a tool that
    /// was not placed on the previous frame (swapped in by the rack, or shown again), and after
    /// Forget (ResetTool, scripted placements). Something that moves onto a resting tool does not
    /// push it out, and a tool that starts overlapping can leave in any direction (never trapped).
    /// The sides of the jaws are not checked: they must close around tissue and rings.
    ///
    /// No telemetry, event or contract change: positions in pose lines are where the tip was drawn.
    /// Kill switch: -noTipBlock on the command line.
    /// </summary>
    public static class TipBlocker
    {
        public const string OffSwitch = "-noTipBlock";
        /// <summary>Radius of the swept sphere at the tip, meters.</summary>
        public const float TipRadius = 0.001f;
        /// <summary>Gap left between the swept sphere and the surface it stops at, meters.</summary>
        public const float Skin = 0.0003f;
        /// <summary>
        /// How far the tip may press into an organ whose collider is a chain of CapsuleColliders (the
        /// gallbladder in chole_cvs, built from slices of its mesh), meters. Those capsules are a coarse
        /// proxy that bulges past the real surface, most at the neck over the cystic tubes and plate, and
        /// the gallbladder wall gives under an instrument. The tip stops at the capsule shrunk by this much,
        /// tested every frame from where the tip is, so it never sinks further. Mesh colliders (liver,
        /// duodenum, context organs) get no allowance.
        /// </summary>
        public const float CapsuleGiveM = 0.004f;

        // The give in use for the current Move (CapsuleGiveM, or 0 for a grasper: see Move). Outside Move
        // (ShaftBlocker, TipBlockerOnPath called by tests) it is CapsuleGiveM.
        static float _give = CapsuleGiveM;
        static readonly Collider[] MoveOverlaps = new Collider[64];
        /// <summary>Radius of the shaft capsule, meters (a 5 mm instrument).</summary>
        public const float ShaftRadius = 0.0025f;
        /// <summary>
        /// Shaft just behind the working end that may press into tissue, meters: the tubes lie on the
        /// liver, and real tissue gives a little under the instrument. Fixed props get no allowance.
        /// </summary>
        public const float ShaftGiveM = 0.010f;
        /// <summary>Longest stretch of shaft checked behind the working end, meters.</summary>
        public const float ShaftCheckLength = 0.30f;
        const int MaxSlides = 2;
        const int Bisections = 10;

        struct Placed { public Vector3 Tip; public int Frame; }

        static readonly RaycastHit[] Hits = new RaycastHit[128];
        static readonly Collider[] Overlaps = new Collider[64];
        static readonly Dictionary<int, Placed> Last = new Dictionary<int, Placed>();
        static bool? _enabled;

        /// <summary>Default: on unless -noTipBlock is on the command line. Tests may set it.</summary>
        public static bool Enabled
        {
            get
            {
                if (_enabled == null) _enabled = Array.IndexOf(Environment.GetCommandLineArgs(), OffSwitch) < 0;
                return _enabled.Value;
            }
            set { _enabled = value; }
        }

        /// <summary>The tool's next placement goes straight to its target (a reset or scripted jump).</summary>
        public static void Forget(Transform tool)
        {
            if (tool != null) Last.Remove(tool.GetInstanceID());
        }

        /// <summary>
        /// Where the tip of tool may go this frame on its way to target, checking the tip only.
        /// held is the structure the tool holds (it moves with the tool), or null.
        /// </summary>
        public static Vector3 Move(Transform tool, Vector3 target, AnatomyStructure held)
        {
            return Move(tool, target, held, null, Vector3.zero, -1f);
        }

        /// <summary>
        /// Where the tip of tool may go this frame on its way to target, keeping both the tip and the
        /// shaft out of solid things. The shaft runs from the tip back toward pivot (the port);
        /// workingLength is the length of the jaws, blades or rod in front of it (a negative value
        /// skips the shaft). held is the structure the tool holds, heldObject the loose object it
        /// carries (a peg-board ring), each or both null.
        /// </summary>
        public static Vector3 Move(Transform tool, Vector3 target, AnatomyStructure held, Transform heldObject,
                                   Vector3 pivot, float workingLength)
        {
            return Move(tool, target, held, heldObject, pivot, workingLength, CapsuleGiveM);
        }

        /// <summary>
        /// Move with the capsule give chosen by the caller. Graspers pass 0: their jaws close on the capsule
        /// surface. With the give the retracting grasper took the gallbladder 4 mm deeper and retraction
        /// stopped at 22.5 of 35 degrees (25.7 without), the gallbladder hid the cystic artery and
        /// critical_view failed. Instruments
        /// (hook, clip applier, scissors) keep CapsuleGiveM so they reach the neck over the cystic tubes.
        /// </summary>
        public static Vector3 Move(Transform tool, Vector3 target, AnatomyStructure held, Transform heldObject,
                                   Vector3 pivot, float workingLength, float capsuleGive)
        {
            if (tool == null) return target;
            _give = Mathf.Max(0f, capsuleGive);
            try { return MoveChecked(tool, target, held, heldObject, pivot, workingLength); }
            finally { _give = CapsuleGiveM; }
        }

        static Vector3 MoveChecked(Transform tool, Vector3 target, AnatomyStructure held, Transform heldObject,
                                   Vector3 pivot, float workingLength)
        {
            int id = tool.GetInstanceID();
            int frame = Time.frameCount;
            Placed last;
            bool known = Last.TryGetValue(id, out last);
            bool check = Enabled && known && frame - last.Frame <= 1;
            Vector3 tip = target;
            if (check)
            {
                tip = Sweep(last.Tip, target, tool, held, heldObject);
                if (workingLength >= 0f) tip = KeepShaftClear(last.Tip, tip, tool, held, heldObject, pivot, workingLength);
            }
            Last[id] = new Placed { Tip = tip, Frame = frame };
            return tip;
        }

        static Vector3 KeepShaftClear(Vector3 from, Vector3 to, Transform tool, AnatomyStructure held, Transform heldObject,
                                      Vector3 pivot, float workingLength)
        {
            if (ShaftClear(to, tool, held, heldObject, pivot, workingLength)) return to;
            if (!ShaftClear(from, tool, held, heldObject, pivot, workingLength)) return to; // already overlapping: never trap
            float lo = 0f, hi = 1f; // lo is always clear
            for (int i = 0; i < Bisections; i++)
            {
                float mid = (lo + hi) * 0.5f;
                if (ShaftClear(Vector3.Lerp(from, to, mid), tool, held, heldObject, pivot, workingLength)) lo = mid; else hi = mid;
            }
            // The straight line from from to the bisected point may cut a corner the tip sweep went around.
            Vector3 p = Sweep(from, Vector3.Lerp(from, to, lo), tool, held, heldObject);
            if (!ShaftClear(p, tool, held, heldObject, pivot, workingLength)) p = from;
            // Slide: try what is left of the move one axis at a time, largest first. Each step is a tip
            // sweep too, so a slide never carries the tip into tissue.
            Vector3 rest = to - p;
            for (int pass = 0; pass < 3; pass++)
            {
                int axis = 0;
                float best = 0f;
                for (int a = 0; a < 3; a++)
                {
                    float m = Mathf.Abs(rest[a]);
                    if (m > best) { best = m; axis = a; }
                }
                if (best < 1e-6f) break;
                Vector3 step = Vector3.zero;
                step[axis] = rest[axis];
                rest[axis] = 0f;
                Vector3 q = Sweep(p, p + step, tool, held, heldObject);
                if (ShaftClear(q, tool, held, heldObject, pivot, workingLength)) p = q;
            }
            return p;
        }

        /// <summary>True when the shaft of a tool with its tip at tip touches nothing solid.</summary>
        public static bool ShaftClear(Vector3 tip, Transform tool, AnatomyStructure held, Transform heldObject,
                                      Vector3 pivot, float workingLength)
        {
            return ShaftBlocker(tip, tool, held, heldObject, pivot, workingLength) == null;
        }

        /// <summary>The first solid collider the shaft of a tool with its tip at tip touches, or null.</summary>
        public static Collider ShaftBlocker(Vector3 tip, Transform tool, AnatomyStructure held, Transform heldObject,
                                            Vector3 pivot, float workingLength)
        {
            Vector3 toTip = tip - pivot;
            float dist = toTip.magnitude;
            if (dist <= workingLength + ShaftRadius * 2f) return null; // no shaft in front of the port
            Vector3 dir = toTip / dist;
            Vector3 b = tip - dir * Mathf.Min(dist, workingLength + ShaftCheckLength);
            Collider hit = FirstShaftSolid(tip - dir * (workingLength + ShaftRadius), b, tool, held, heldObject, false);
            if (hit != null) return hit; // fixed props and loose objects: the whole shaft
            if (dist <= workingLength + ShaftGiveM + ShaftRadius * 2f) return null;
            return FirstShaftSolid(tip - dir * (workingLength + ShaftGiveM + ShaftRadius), b, tool, held, heldObject, true);
        }

        static Collider FirstShaftSolid(Vector3 a, Vector3 b, Transform tool, AnatomyStructure held, Transform heldObject, bool anatomy)
        {
            int n = Physics.OverlapCapsuleNonAlloc(a, b, ShaftRadius, Overlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider c = Overlaps[i];
                if (!ShaftSolid(c, tool, held, heldObject)) continue;
                bool isAnatomy = c.GetComponentInParent<AnatomyStructure>() != null;
                if (isAnatomy != anatomy) continue;
                if (isAnatomy && c is CapsuleCollider cap)
                {
                    // Soft capsule organ: only its capsule shrunk by CapsuleGiveM blocks the shaft.
                    Vector3 ca, cb;
                    float r;
                    WorldCapsule(cap, out ca, out cb, out r);
                    if (SegmentDistance(a, b, ca, cb) > Mathf.Max(0f, r - _give) + ShaftRadius) continue;
                }
                return c;
            }
            // A full buffer may have cut off a solid collider: count it as blocked, never as clear.
            if (n >= Overlaps.Length) return Overlaps[0];
            return null;
        }

        /// <summary>
        /// For tests and diagnostics: the first solid collider the tip would meet moving from from to to
        /// (the same sweep Move uses), or null when the way is clear.
        /// </summary>
        public static Collider TipBlockerOnPath(Vector3 from, Vector3 to, Transform tool, AnatomyStructure held, Transform heldObject)
        {
            Vector3 move = to - from;
            float length = move.magnitude;
            if (length < 1e-6f) return null;
            Vector3 dir = move / length;
            Collider best = null;
            float bestD = float.PositiveInfinity;
            int n = Physics.SphereCastNonAlloc(from, TipRadius, dir, Hits, length + Skin, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = Hits[i];
                if (h.distance <= 0f && h.point == Vector3.zero) continue;
                if (h.distance < bestD && TipSolid(h.collider, tool, held, heldObject)) { bestD = h.distance; best = h.collider; }
            }
            n = Physics.RaycastNonAlloc(from, dir, Hits, length + TipRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = Hits[i];
                if (h.distance <= 0f) continue;
                float d = Mathf.Max(0f, h.distance - TipRadius);
                if (d < bestD && TipSolid(h.collider, tool, held, heldObject)) { bestD = d; best = h.collider; }
            }
            float capD = bestD;
            Vector3 capN = Vector3.zero;
            SoftCapsuleHit(from, dir, length + Skin, tool, held, heldObject, ref capD, ref capN);
            if (capD < bestD)
            {
                int m = Physics.OverlapCapsuleNonAlloc(from, to, TipRadius, MoveOverlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < m; i++) if (MoveOverlaps[i] is CapsuleCollider && MoveOverlaps[i].GetComponentInParent<AnatomyStructure>() != null) return MoveOverlaps[i];
            }
            return best;
        }

        static Vector3 Sweep(Vector3 from, Vector3 to, Transform tool, AnatomyStructure held, Transform heldObject)
        {
            Vector3 p = from;
            Vector3 move = to - from;
            for (int i = 0; i <= MaxSlides; i++)
            {
                float length = move.magnitude;
                if (length < 1e-6f) return p;
                Vector3 dir = move / length;
                float hitDistance;
                Vector3 hitNormal;
                if (!FirstSolid(p, dir, length + Skin, tool, held, heldObject, out hitDistance, out hitNormal)) return p + move;
                float advance = Mathf.Clamp(hitDistance - Skin, 0f, length);
                p += dir * advance;
                move = Vector3.ProjectOnPlane(move - dir * advance, hitNormal);
            }
            return p; // out of slides: stay at the last surface met
        }

        // The sphere cast can miss a large concave MeshCollider (seen on the liver: 2 of 17 screen points),
        // so a ray along the same move backs it up; a ray hit counts as a sphere hit TipRadius earlier.
        static bool FirstSolid(Vector3 origin, Vector3 dir, float distance, Transform tool, AnatomyStructure held, Transform heldObject,
                               out float hitDistance, out Vector3 hitNormal)
        {
            hitDistance = float.PositiveInfinity;
            hitNormal = Vector3.zero;
            int n = Physics.SphereCastNonAlloc(origin, TipRadius, dir, Hits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = Hits[i];
                if (h.distance <= 0f && h.point == Vector3.zero) continue; // started inside it: never trap the tip
                if (h.distance >= hitDistance || !TipSolid(h.collider, tool, held, heldObject)) continue;
                hitDistance = h.distance;
                hitNormal = h.normal;
            }
            n = Physics.RaycastNonAlloc(origin, dir, Hits, distance + TipRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = Hits[i];
                if (h.distance <= 0f) continue; // started inside it: never trap the tip
                float d = Mathf.Max(0f, h.distance - TipRadius);
                if (d >= hitDistance || !TipSolid(h.collider, tool, held, heldObject)) continue;
                hitDistance = d;
                hitNormal = h.normal;
            }
            SoftCapsuleHit(origin, dir, distance, tool, held, heldObject, ref hitDistance, ref hitNormal);
            return hitDistance < float.PositiveInfinity;
        }

        // Anatomy CapsuleColliders, shrunk by CapsuleGiveM: the first point along the move where the tip
        // sphere touches the shrunk capsule. A tip already inside the shrunk capsule is never stopped by it.
        static void SoftCapsuleHit(Vector3 origin, Vector3 dir, float distance, Transform tool, AnatomyStructure held,
                                   Transform heldObject, ref float hitDistance, ref Vector3 hitNormal)
        {
            Vector3 end = origin + dir * distance;
            int n = Physics.OverlapCapsuleNonAlloc(origin, end, TipRadius, MoveOverlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                CapsuleCollider cap = MoveOverlaps[i] as CapsuleCollider;
                if (cap == null || !cap.enabled || Mine(cap, tool, heldObject)) continue;
                AnatomyStructure s = cap.GetComponentInParent<AnatomyStructure>();
                if (s == null || s.IsTube || s == held) continue;
                Vector3 a, b;
                float r;
                WorldCapsule(cap, out a, out b, out r);
                float reach = Mathf.Max(0f, r - _give) + TipRadius;
                if (DistToSegment(origin, a, b) <= reach) continue; // already inside: never trap
                // March in 0.25 mm steps, then bisect the crossing.
                int steps = Mathf.Clamp(Mathf.CeilToInt(distance / 0.00025f), 1, 400);
                float prev = 0f;
                for (int k = 1; k <= steps; k++)
                {
                    float t = distance * k / steps;
                    if (t >= hitDistance) break;
                    if (DistToSegment(origin + dir * t, a, b) > reach) { prev = t; continue; }
                    float lo = prev, hi = t;
                    for (int j = 0; j < 12; j++)
                    {
                        float mid = 0.5f * (lo + hi);
                        if (DistToSegment(origin + dir * mid, a, b) > reach) lo = mid; else hi = mid;
                    }
                    Vector3 p = origin + dir * lo;
                    Vector3 nrm = p - ClosestOnSegment(p, a, b);
                    hitDistance = lo;
                    hitNormal = nrm.sqrMagnitude > 1e-12f ? nrm.normalized : -dir;
                    break;
                }
            }
        }

        static void WorldCapsule(CapsuleCollider c, out Vector3 a, out Vector3 b, out float radius)
        {
            Vector3 axis = c.direction == 0 ? Vector3.right : (c.direction == 1 ? Vector3.up : Vector3.forward);
            Vector3 ls = c.transform.lossyScale;
            float axisScale = Mathf.Abs(c.direction == 0 ? ls.x : (c.direction == 1 ? ls.y : ls.z));
            float radScale = c.direction == 0 ? Mathf.Max(Mathf.Abs(ls.y), Mathf.Abs(ls.z))
                           : (c.direction == 1 ? Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.z)) : Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.y)));
            radius = c.radius * radScale;
            float half = Mathf.Max(0f, c.height * axisScale * 0.5f - radius);
            Vector3 centre = c.transform.TransformPoint(c.center);
            Vector3 w = c.transform.TransformDirection(axis).normalized;
            a = centre - w * half;
            b = centre + w * half;
        }

        static Vector3 ClosestOnSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < 1e-12f) return a;
            return a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2);
        }

        static float DistToSegment(Vector3 p, Vector3 a, Vector3 b) { return (p - ClosestOnSegment(p, a, b)).magnitude; }

        // Shortest distance between segments p0-p1 and q0-q1 (sampled on the first, exact on the second; 1 mm steps).
        static float SegmentDistance(Vector3 p0, Vector3 p1, Vector3 q0, Vector3 q1)
        {
            int steps = Mathf.Clamp(Mathf.CeilToInt((p1 - p0).magnitude / 0.001f), 1, 400);
            float best = float.PositiveInfinity;
            for (int k = 0; k <= steps; k++) best = Mathf.Min(best, DistToSegment(Vector3.Lerp(p0, p1, k / (float)steps), q0, q1));
            return best;
        }

        static bool Mine(Collider col, Transform tool, Transform heldObject)
        {
            return col == null || col.isTrigger || col.transform.IsChildOf(tool)
                || (heldObject != null && col.transform.IsChildOf(heldObject));
        }

        static bool TipSolid(Collider col, Transform tool, AnatomyStructure held, Transform heldObject)
        {
            if (Mine(col, tool, heldObject)) return false;
            AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
            if (s != null) return !s.IsTube && s != held && !(col is CapsuleCollider); // capsules: SoftCapsuleHit
            return col.attachedRigidbody == null; // fixed props block; loose objects (rings) do not
        }

        static bool ShaftSolid(Collider col, Transform tool, AnatomyStructure held, Transform heldObject)
        {
            if (Mine(col, tool, heldObject)) return false;
            AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
            if (s != null) return !s.IsTube && s != held && !ContextOrganClearance.IsSeeThrough(s); // tubes lie under the working end; a see-through teaching organ is left out like in the sight tests
            return col.attachedRigidbody == null || !col.attachedRigidbody.transform.IsChildOf(tool);
        }
    }
}
