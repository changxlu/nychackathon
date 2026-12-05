using System;
using System.Collections.Generic;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// Stops an instrument tip at the surface of solid anatomy instead of letting it pass through.
    ///
    /// Each frame the tip's move from where it was last placed to where input wants it is swept as
    /// a 1 mm sphere (SphereCast). At the first solid surface the tip stops 0.3 mm short, and what
    /// is left of the move slides along that surface (at most two slides). The tool writes the
    /// result back to TargetPosition, so input pushing into tissue does not build up a hidden offset.
    ///
    /// Solid: any enabled, non-trigger collider under an AnatomyStructure that is not a tube (liver,
    /// gallbladder capsules, context organs while shown). Not solid: tubes (cystic duct and artery,
    /// bile duct: jaws, clips and scissors must straddle them), the structure the grasper holds, the
    /// tool's own colliders, and everything that is not anatomy (peg board, room, table). Hidden
    /// context organs have no collider, so they do not block.
    ///
    /// Not swept, the tip goes straight to its target: the first placement of a tool, a tool that
    /// was not placed on the previous frame (swapped in by the rack, or shown again), and after
    /// Forget (ResetTool, scripted placements). A structure that moves onto a resting tip does not
    /// push it out, and a tip that starts overlapping a surface can leave it in any direction.
    /// Only the tip point is swept: the shaft and the sides of the jaws can still cross tissue.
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
        const int MaxSlides = 2;

        struct Placed { public Vector3 Tip; public int Frame; }

        static readonly RaycastHit[] Hits = new RaycastHit[128];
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
        /// Where the tip of tool may go this frame on its way to target. held is the structure the
        /// tool holds (it moves with the tool), or null.
        /// </summary>
        public static Vector3 Move(Transform tool, Vector3 target, AnatomyStructure held)
        {
            if (tool == null) return target;
            int id = tool.GetInstanceID();
            int frame = Time.frameCount;
            Placed last;
            bool known = Last.TryGetValue(id, out last);
            bool sweep = Enabled && known && frame - last.Frame <= 1;
            Vector3 tip = sweep ? Sweep(last.Tip, target, tool, held) : target;
            Last[id] = new Placed { Tip = tip, Frame = frame };
            return tip;
        }

        static Vector3 Sweep(Vector3 from, Vector3 to, Transform tool, AnatomyStructure held)
        {
            Vector3 p = from;
            Vector3 move = to - from;
            for (int i = 0; i <= MaxSlides; i++)
            {
                float length = move.magnitude;
                if (length < 1e-6f) return p;
                Vector3 dir = move / length;
                RaycastHit hit;
                if (!FirstSolid(p, dir, length + Skin, tool, held, out hit)) return p + move;
                float advance = Mathf.Clamp(hit.distance - Skin, 0f, length);
                p += dir * advance;
                move = Vector3.ProjectOnPlane(move - dir * advance, hit.normal);
            }
            return p; // out of slides: stay at the last surface met
        }

        static bool FirstSolid(Vector3 origin, Vector3 dir, float distance, Transform tool, AnatomyStructure held, out RaycastHit first)
        {
            first = default(RaycastHit);
            float best = float.PositiveInfinity;
            int n = Physics.SphereCastNonAlloc(origin, TipRadius, dir, Hits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = Hits[i];
                if (h.distance <= 0f && h.point == Vector3.zero) continue; // started inside it: never trap the tip
                if (h.distance >= best || !Solid(h.collider, tool, held)) continue;
                best = h.distance;
                first = h;
            }
            return best < float.PositiveInfinity;
        }

        static bool Solid(Collider col, Transform tool, AnatomyStructure held)
        {
            if (col == null || col.isTrigger || col.transform.IsChildOf(tool)) return false;
            AnatomyStructure s = col.GetComponentInParent<AnatomyStructure>();
            return s != null && !s.IsTube && s != held;
        }
    }
}
