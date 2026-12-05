using System.Collections.Generic;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// The contact queries the tools use (design section 5), against colliders that belong to an
    /// AnatomyStructure, triggers ignored. Nearest is an overlap sphere at a tool tip; the structure
    /// reported as contact is the one whose collider surface is nearest the tip. InClosingJaws is the
    /// grasper's bite: what its visible jaw parts pass through while they close.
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

        const int MaxSweepSteps = 32;
        static readonly List<MeshFilter> PartMeshes = new List<MeshFilter>();

        /// <summary>
        /// The grasper's bite. Clears all and fills it with every distinct structure whose solid
        /// collider the visible jaw parts pass through while they close from open01 (0 closed, 1
        /// fully open) to closed, in no order. The parts are owner A's model jaws when a model with
        /// jaws is given, else B's two blades (each blade's parent is its hinge, turned about local X
        /// by primitiveOpenDeg * open01, the upper blade upward). Each part is the box around its
        /// meshes in its hinge's space, turned about the hinge from open to closed; the turn is
        /// sampled finely enough that neighbouring boxes overlap at the part's far end. open01 = 0
        /// queries only the closed jaw.
        /// </summary>
        public static void InClosingJaws(ToolModel model, Renderer upperBlade, Renderer lowerBlade,
                                         float primitiveOpenDeg, float open01, List<AnatomyStructure> all)
        {
            all.Clear();
            open01 = Mathf.Clamp01(open01);
            if (model != null && model.JawCount > 0)
            {
                for (int i = 0; i < model.JawCount; i++)
                {
                    Transform node = model.JawNode(i);
                    if (node != null) SweepPart(node, model.JawLocalRotation(i, open01), model.JawLocalRotation(i, 0f), all);
                }
                return;
            }
            if (upperBlade != null && upperBlade.transform.parent != null)
                SweepPart(upperBlade.transform.parent, Quaternion.AngleAxis(-primitiveOpenDeg * open01, Vector3.right), Quaternion.identity, all);
            if (lowerBlade != null && lowerBlade.transform.parent != null)
                SweepPart(lowerBlade.transform.parent, Quaternion.AngleAxis(primitiveOpenDeg * open01, Vector3.right), Quaternion.identity, all);
        }

        // One jaw part turning about its hinge (the node's origin) from the local rotation open to
        // closed, with its parent where it is now.
        static void SweepPart(Transform node, Quaternion open, Quaternion closed, List<AnatomyStructure> all)
        {
            if (!PartBounds(node, out Bounds box)) return;
            Vector3 s = node.lossyScale;
            s = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
            Vector3 centre = Vector3.Scale(box.center, s), half = Vector3.Scale(box.extents, s);
            Quaternion parent = node.parent != null ? node.parent.rotation : Quaternion.identity;
            Vector3 hinge = node.position;
            // Neighbouring samples may move the far end of the box by at most its thinnest width.
            float reach = centre.magnitude + half.magnitude;
            float thin = Mathf.Max(2f * Mathf.Min(half.x, Mathf.Min(half.y, half.z)), 1e-4f);
            float turn = Quaternion.Angle(open, closed) * Mathf.Deg2Rad;
            int steps = turn < 1e-5f ? 0 : Mathf.Clamp(Mathf.CeilToInt(turn * reach / thin), 1, MaxSweepSteps);
            for (int k = 0; k <= steps; k++)
            {
                Quaternion rot = parent * (steps == 0 ? closed : Quaternion.Slerp(open, closed, k / (float)steps));
                AddInBox(hinge + rot * centre, half, rot, all);
            }
        }

        // Box around every mesh under the node, in the node's own space (its scale not applied).
        static bool PartBounds(Transform node, out Bounds box)
        {
            box = default(Bounds);
            bool any = false;
            node.GetComponentsInChildren(true, PartMeshes);
            Matrix4x4 toNode = node.worldToLocalMatrix;
            for (int i = 0; i < PartMeshes.Count; i++)
            {
                Mesh mesh = PartMeshes[i] != null ? PartMeshes[i].sharedMesh : null;
                if (mesh == null) continue;
                Matrix4x4 m = toNode * PartMeshes[i].transform.localToWorldMatrix;
                Bounds mb = mesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f));
                    Vector3 p = m.MultiplyPoint3x4(corner);
                    if (!any) { box = new Bounds(p, Vector3.zero); any = true; }
                    else box.Encapsulate(p);
                }
            }
            PartMeshes.Clear();
            return any;
        }

        // Adds every distinct structure whose solid collider overlaps the box (no clearing).
        static void AddInBox(Vector3 centre, Vector3 half, Quaternion rotation, List<AnatomyStructure> all)
        {
            int n = Physics.OverlapBoxNonAlloc(centre, half, Hits, rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                AnatomyStructure s = Hits[i] != null ? Hits[i].GetComponentInParent<AnatomyStructure>() : null;
                Hits[i] = null;
                if (s == null || string.IsNullOrEmpty(s.Id) || all.Contains(s)) continue;
                all.Add(s);
            }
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
