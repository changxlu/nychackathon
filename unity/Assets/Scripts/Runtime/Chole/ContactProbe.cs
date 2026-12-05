using System.Collections.Generic;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// The one contact query every tool uses (design section 5): an overlap sphere at the tip
    /// against colliders that belong to an AnatomyStructure, triggers ignored. The structure
    /// reported as contact is the one whose collider surface is nearest the tip.
    ///
    /// Nearest is by Collider.ClosestPoint where PhysX offers it (box, sphere, capsule, convex
    /// mesh). A non-convex MeshCollider (the liver) has no ClosestPoint, so its distance is found
    /// by shrinking the query sphere until the mesh no longer overlaps it (5 halvings, about 3 %
    /// of the radius). Equal distances go to a critical structure first, then to the lower ID, so
    /// the result never depends on the order PhysX returns colliders in.
    ///
    /// Main thread only (shared buffers, no allocation per call).
    /// </summary>
    public static class ContactProbe
    {
        const int Capacity = 48;
        const int MeshSteps = 5;
        const float Tie = 1e-6f;

        static readonly Collider[] Hits = new Collider[Capacity];
        static readonly AnatomyStructure[] Owners = new AnatomyStructure[Capacity];
        static readonly Collider[] Shrink = new Collider[Capacity];
        static readonly List<Collider> Owned = new List<Collider>();

        /// <summary>
        /// The structure nearest the centre among those overlapping the sphere, or null.
        /// all (optional) is cleared and filled with every distinct structure in the sphere, in no order.
        /// </summary>
        public static AnatomyStructure Nearest(Vector3 centre, float radius, List<AnatomyStructure> all)
        {
            if (all != null) all.Clear();
            int n = Physics.OverlapSphereNonAlloc(centre, radius, Hits, ~0, QueryTriggerInteraction.Ignore);

            AnatomyStructure first = null;
            bool several = false;
            for (int i = 0; i < n; i++)
            {
                AnatomyStructure s = Hits[i] != null ? Hits[i].GetComponentInParent<AnatomyStructure>() : null;
                if (s != null && string.IsNullOrEmpty(s.Id)) s = null;
                Owners[i] = s;
                if (s == null) continue;
                if (all != null && !all.Contains(s)) all.Add(s);
                if (first == null) first = s;
                else if (first != s) several = true;
            }

            AnatomyStructure best = first;
            if (several)
            {
                best = null;
                float bestDistance = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    AnatomyStructure s = Owners[i];
                    if (s == null) continue;
                    float d = Distance(Hits[i], centre, radius);
                    if (best == null || d < bestDistance - Tie || (d <= bestDistance + Tie && s != best && Before(s, best)))
                    {
                        best = s;
                        if (d < bestDistance) bestDistance = d;
                    }
                }
            }

            for (int i = 0; i < n; i++) { Hits[i] = null; Owners[i] = null; }
            return best;
        }

        /// <summary>
        /// Of the critical structures in inSphere (what Nearest found in the same sphere), the one
        /// whose collider surface is nearest centre, or null when none is critical. A probe that
        /// overlaps two critical structures, for example a cystic duct and artery a few millimetres
        /// apart, names one of them, so one jaw closure or one burn writes at most one
        /// critical_contact line. Equal distances go to the lower ID. One critical structure in the
        /// sphere is returned without a distance query.
        /// </summary>
        public static AnatomyStructure NearestCritical(Vector3 centre, float radius, IReadOnlyList<AnatomyStructure> inSphere)
        {
            if (inSphere == null) return null;
            AnatomyStructure only = null;
            int critical = 0;
            for (int i = 0; i < inSphere.Count; i++)
                if (inSphere[i] != null && inSphere[i].Critical && inSphere[i] != only) { only = inSphere[i]; critical++; }
            if (critical <= 1) return only;

            AnatomyStructure best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < inSphere.Count; i++)
            {
                AnatomyStructure s = inSphere[i];
                if (s == null || !s.Critical) continue;
                float d = StructureDistance(s, centre, radius);
                if (best == null || d < bestDistance - Tie)
                {
                    best = s;
                    bestDistance = d;
                }
                else if (d <= bestDistance + Tie && s != best && string.CompareOrdinal(s.Id, best.Id) < 0)
                {
                    best = s;
                    bestDistance = Mathf.Min(bestDistance, d);
                }
            }
            return best;
        }

        // Distance from a point to the nearest enabled, solid collider the structure owns (its own
        // colliders, not those of a structure nested under it), capped at radius.
        static float StructureDistance(AnatomyStructure s, Vector3 point, float radius)
        {
            float d = radius;
            s.GetComponentsInChildren(false, Owned);
            for (int i = 0; i < Owned.Count; i++)
            {
                Collider col = Owned[i];
                if (col == null || !col.enabled || col.isTrigger) continue;
                if (col.GetComponentInParent<AnatomyStructure>() != s) continue;
                float cd = Distance(col, point, radius);
                if (cd < d) d = cd;
            }
            Owned.Clear();
            return d;
        }

        // Tie order: critical first, then ordinal ID.
        static bool Before(AnatomyStructure a, AnatomyStructure b)
        {
            if (a.Critical != b.Critical) return a.Critical;
            return string.CompareOrdinal(a.Id, b.Id) < 0;
        }

        /// <summary>
        /// Distance from a point to the collider's surface, 0 inside a solid shape. Only meaningful up
        /// to radius: a shape with no closest-point query that is farther away reports radius.
        /// </summary>
        public static float Distance(Collider col, Vector3 point, float radius)
        {
            if (col == null) return radius;
            var mesh = col as MeshCollider;
            if (col is CapsuleCollider || col is SphereCollider || col is BoxCollider || (mesh != null && mesh.convex))
                return (col.ClosestPoint(point) - point).magnitude;
            if (mesh == null) return radius; // a shape PhysX has no closest-point query for

            // Non-convex mesh: the smallest sphere around the point that still overlaps it.
            float lo = 0f, hi = radius;
            for (int k = 0; k < MeshSteps; k++)
            {
                float mid = 0.5f * (lo + hi);
                if (Overlaps(col, point, mid)) hi = mid;
                else lo = mid;
            }
            return hi;
        }

        static bool Overlaps(Collider col, Vector3 point, float radius)
        {
            int n = Physics.OverlapSphereNonAlloc(point, radius, Shrink, ~0, QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                if (Shrink[i] == col) found = true;
                Shrink[i] = null;
            }
            return found;
        }

        /// <summary>
        /// Distance from a world point to the surface of a capsule collider, 0 inside. Computed from
        /// the collider's Transform, so it is right in the same frame the Transform was moved (no
        /// physics sync needed). Assumes uniform scale, which is all this project uses.
        /// </summary>
        public static float DistanceToCapsule(CapsuleCollider capsule, Vector3 worldPoint)
        {
            if (capsule == null) return float.MaxValue;
            Transform t = capsule.transform;
            float scale = Mathf.Abs(t.lossyScale.x);
            float radius = capsule.radius * scale;
            float half = Mathf.Max(0f, capsule.height * scale * 0.5f - radius);
            Vector3 axis = capsule.direction == 0 ? t.right : capsule.direction == 1 ? t.up : t.forward;
            Vector3 centre = t.TransformPoint(capsule.center);
            Vector3 a = centre - axis * half;
            Vector3 b = centre + axis * half;
            return Mathf.Max(0f, (ClosestOnSegment(a, b, worldPoint) - worldPoint).magnitude - radius);
        }

        /// <summary>The point of segment a-b nearest p.</summary>
        public static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < 1e-16f) return a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2);
            return a + ab * t;
        }
    }
}
