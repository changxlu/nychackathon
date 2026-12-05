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
    /// (peg board, pegs, table). Not solid for the tip: tubes (jaws, clips and scissors straddle them)
    /// and loose objects (rings: the jaws must reach around them).
    ///
    /// Shaft: the part from behind the working end back toward the port is a 2.5 mm capsule (against
    /// anatomy the first ShaftGiveM behind the working end may press in, as tissue gives). If the
    /// new tip would put it inside anything solid, the tip goes only as far along its move as keeps
    /// the shaft clear (bisection), then tries each axis of the rest of the move on its own (a slide).
    /// Solid for the shaft: all of the above plus loose objects, except what this tool holds and an organ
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
            if (tool == null) return target;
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
                if (isAnatomy == anatomy) return c;
            }
            // A full buffer may have cut off a solid collider: count it as blocked, never as clear.
            if (n >= Overlaps.Length) return Overlaps[0];
            return null;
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
            return hitDistance < float.PositiveInfinity;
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
            if (s != null) return !s.IsTube && s != held;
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
