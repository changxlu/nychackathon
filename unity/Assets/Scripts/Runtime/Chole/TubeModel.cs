using System.Collections.Generic;
using UnityEngine;

namespace SurgSim
{
    /// <summary>
    /// A tubular structure of the loaded case (manifest tissue "duct" or "vessel"), as the chole_cvs
    /// mechanics see it: a centreline derived from A's surface mesh, its length, a radius estimate
    /// and the capsule chain that is its collider while the task is shown.
    ///
    /// Sits on the structure's root GameObject (next to its AnatomyStructure), so a collider hit can
    /// find it with GetComponentInParent&lt;TubeModel&gt;(). Built by CholeScene, destroyed with the case.
    ///
    /// Parameter s runs 0..1 by arc length. s = 0 is the end nearest the gallbladder, s = 1 the far
    /// end. The centreline is stored in the structure's local space and every query converts to
    /// world space, so it stays right if a later part moves or re-parents the tube.
    ///
    /// The centreline is derived, not modelled: B's estimate from A's vertices (Fit), good to about
    /// half a millimetre on case_001's tubes. It is a simulation aid, not anatomy.
    /// </summary>
    public class TubeModel : MonoBehaviour
    {
        /// <summary>The structure this tube is.</summary>
        public AnatomyStructure Structure { get; private set; }
        /// <summary>Structure ID (same as Structure.Id).</summary>
        public string Id { get { return Structure != null ? Structure.Id : null; } }
        /// <summary>Centreline length, meters (world, at build time).</summary>
        public float Length { get; private set; }
        /// <summary>Mean distance of the mesh vertices from the centreline, meters.</summary>
        public float Radius { get; private set; }
        /// <summary>Number of centreline points.</summary>
        public int PointCount { get { return _local != null ? _local.Length : 0; } }
        /// <summary>The capsule chain built for this tube, ordered from s = 0 to s = 1.</summary>
        public IReadOnlyList<CapsuleCollider> Capsules { get { return _capsules; } }

        Vector3[] _local;   // centreline, structure-local space
        float[] _cum;       // arc length at each point, local units
        float _localLength;
        readonly List<CapsuleCollider> _capsules = new List<CapsuleCollider>();

        /// <summary>
        /// Sets the centreline from world points ordered from the gallbladder end (s = 0), and the
        /// radius. Called once by CholeScene.
        /// </summary>
        public void Init(AnatomyStructure structure, Vector3[] worldPoints, float radius)
        {
            Structure = structure;
            Radius = radius;
            _local = new Vector3[worldPoints.Length];
            for (int i = 0; i < worldPoints.Length; i++) _local[i] = transform.InverseTransformPoint(worldPoints[i]);
            _cum = new float[_local.Length];
            for (int i = 1; i < _local.Length; i++) _cum[i] = _cum[i - 1] + (_local[i] - _local[i - 1]).magnitude;
            _localLength = _cum.Length > 0 ? _cum[_cum.Length - 1] : 0f;
            float length = 0f;
            for (int i = 1; i < worldPoints.Length; i++) length += (worldPoints[i] - worldPoints[i - 1]).magnitude;
            Length = length;
        }

        /// <summary>Adds a capsule of this tube's chain (CholeScene calls it in s order).</summary>
        public void AddCapsule(CapsuleCollider capsule)
        {
            if (capsule != null) _capsules.Add(capsule);
        }

        /// <summary>Centreline point i in world space.</summary>
        public Vector3 Point(int i)
        {
            return transform.TransformPoint(_local[Mathf.Clamp(i, 0, _local.Length - 1)]);
        }

        /// <summary>World point on the centreline at parameter s (clamped to 0..1).</summary>
        public Vector3 PointAt(float s)
        {
            if (_local == null || _local.Length == 0) return transform.position;
            if (_local.Length == 1 || _localLength <= 0f) return transform.TransformPoint(_local[0]);
            float target = Mathf.Clamp01(s) * _localLength;
            int i = Segment(target);
            float seg = _cum[i + 1] - _cum[i];
            float t = seg > 1e-12f ? (target - _cum[i]) / seg : 0f;
            return transform.TransformPoint(Vector3.Lerp(_local[i], _local[i + 1], t));
        }

        /// <summary>Unit world direction of the centreline at s, pointing toward s = 1.</summary>
        public Vector3 TangentAt(float s)
        {
            if (_local == null || _local.Length < 2) return transform.forward;
            int i = Segment(Mathf.Clamp01(s) * _localLength);
            Vector3 d = transform.TransformVector(_local[i + 1] - _local[i]);
            return d.sqrMagnitude > 1e-16f ? d.normalized : transform.forward;
        }

        /// <summary>Parameter s (0..1) of the centreline point nearest a world point.</summary>
        public float ParamOf(Vector3 worldPoint)
        {
            float distance;
            return ParamOf(worldPoint, out distance);
        }

        /// <summary>Parameter s (0..1) of the centreline point nearest a world point, and its world distance from the centreline.</summary>
        public float ParamOf(Vector3 worldPoint, out float distance)
        {
            distance = float.MaxValue;
            if (_local == null || _local.Length == 0) return 0f;
            if (_local.Length == 1 || _localLength <= 0f)
            {
                distance = (worldPoint - transform.TransformPoint(_local[0])).magnitude;
                return 0f;
            }
            Vector3 q = transform.InverseTransformPoint(worldPoint);
            float best = float.MaxValue, bestArc = 0f;
            Vector3 bestPoint = _local[0];
            for (int i = 0; i < _local.Length - 1; i++)
            {
                Vector3 a = _local[i], ab = _local[i + 1] - a;
                float len2 = ab.sqrMagnitude;
                float t = len2 > 1e-16f ? Mathf.Clamp01(Vector3.Dot(q - a, ab) / len2) : 0f;
                Vector3 p = a + ab * t;
                float d = (q - p).sqrMagnitude;
                if (d < best) { best = d; bestArc = _cum[i] + t * Mathf.Sqrt(len2); bestPoint = p; }
            }
            distance = (worldPoint - transform.TransformPoint(bestPoint)).magnitude;
            return bestArc / _localLength;
        }

        int Segment(float arc)
        {
            int last = _local.Length - 2;
            for (int i = 0; i < last; i++) if (arc < _cum[i + 1]) return i;
            return last;
        }

        // ------------------------------------------------------------------------------------------
        // Centreline estimate from surface vertices (used by CholeScene).

        /// <summary>
        /// Centreline of a tube-shaped vertex cloud, world points, ordered along the cloud's principal
        /// axis (orientation is decided by the caller). Method: parameterise the vertices by their
        /// projection on the principal axis; take 'segments' Gaussian-weighted means along the parameter
        /// as points; then, 'iterations' times, re-parameterise every vertex by its nearest point on that
        /// polyline and recompute the means, which lets the line follow a bent tube; extend both ends to the extreme
        /// vertices along the end tangents; resample to segments + 1 points at equal arc length.
        /// Build time only (allocates).
        /// </summary>
        public static Vector3[] FitCentreline(List<Vector3> v, int segments, int iterations)
        {
            int n = v.Count;
            int k = Mathf.Max(4, segments);
            Vector3 c;
            Vector3 axis = PrincipalAxis(v, out c);

            var t = new float[n];
            for (int i = 0; i < n; i++) t[i] = Vector3.Dot(v[i] - c, axis);
            Normalise(t);

            var pts = new Vector3[k];
            var cum = new float[k];
            float sigma = 1f / k;
            for (int it = 0; it <= iterations; it++)
            {
                for (int j = 0; j < k; j++)
                {
                    float u = j / (float)(k - 1);
                    Vector3 sum = Vector3.zero;
                    double wsum = 0.0;
                    for (int i = 0; i < n; i++)
                    {
                        float z = (t[i] - u) / sigma;
                        float w = Mathf.Exp(-0.5f * z * z);
                        sum += v[i] * w;
                        wsum += w;
                    }
                    pts[j] = wsum > 1e-30 ? sum / (float)wsum : c;
                }
                if (it == iterations) break;
                cum[0] = 0f;
                for (int j = 1; j < k; j++) cum[j] = cum[j - 1] + (pts[j] - pts[j - 1]).magnitude;
                for (int i = 0; i < n; i++) t[i] = ArcOf(v[i], pts, cum);
                Normalise(t);
            }

            // Extend the ends to the extreme vertex along the end tangent (base 3 points back).
            int b = Mathf.Min(3, k - 1);
            Vector3 d0 = (pts[0] - pts[b]).normalized;
            Vector3 d1 = (pts[k - 1] - pts[k - 1 - b]).normalized;
            float e0 = 0f, e1 = 0f;
            for (int i = 0; i < n; i++)
            {
                e0 = Mathf.Max(e0, Vector3.Dot(v[i] - pts[0], d0));
                e1 = Mathf.Max(e1, Vector3.Dot(v[i] - pts[k - 1], d1));
            }
            var ext = new Vector3[k + 2];
            ext[0] = pts[0] + d0 * e0;
            for (int j = 0; j < k; j++) ext[j + 1] = pts[j];
            ext[k + 1] = pts[k - 1] + d1 * e1;
            return Resample(ext, k + 1);
        }

        /// <summary>Mean distance from the vertices to a polyline, meters.</summary>
        public static float MeanDistance(List<Vector3> v, Vector3[] line)
        {
            if (v.Count == 0 || line.Length < 2) return 0f;
            double sum = 0.0;
            for (int i = 0; i < v.Count; i++)
            {
                float best = float.MaxValue;
                for (int j = 0; j < line.Length - 1; j++)
                {
                    float d = (v[i] - ContactProbe.ClosestOnSegment(line[j], line[j + 1], v[i])).magnitude;
                    if (d < best) best = d;
                }
                sum += best;
            }
            return (float)(sum / v.Count);
        }

        /// <summary>Unit principal axis of a point cloud (power iteration on the covariance), and its centroid.</summary>
        public static Vector3 PrincipalAxis(List<Vector3> v, out Vector3 centroid)
        {
            centroid = Vector3.zero;
            if (v.Count == 0) return Vector3.forward;
            for (int i = 0; i < v.Count; i++) centroid += v[i];
            centroid /= v.Count;
            double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 d = v[i] - centroid;
                xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z;
                yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z;
            }
            double ax = 1.0, ay = 0.7, az = 0.3;
            for (int it = 0; it < 64; it++)
            {
                double nx = xx * ax + xy * ay + xz * az;
                double ny = xy * ax + yy * ay + yz * az;
                double nz = xz * ax + yz * ay + zz * az;
                double len = System.Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (len < 1e-30) break;
                ax = nx / len; ay = ny / len; az = nz / len;
            }
            var a = new Vector3((float)ax, (float)ay, (float)az);
            return a.sqrMagnitude > 1e-12f ? a.normalized : Vector3.forward;
        }

        static float ArcOf(Vector3 q, Vector3[] pts, float[] cum)
        {
            float best = float.MaxValue, arc = 0f;
            for (int j = 0; j < pts.Length - 1; j++)
            {
                Vector3 a = pts[j], ab = pts[j + 1] - a;
                float len2 = ab.sqrMagnitude;
                if (len2 < 1e-18f) continue;
                float t = Mathf.Clamp01(Vector3.Dot(q - a, ab) / len2);
                float d = (q - (a + ab * t)).sqrMagnitude;
                if (d < best) { best = d; arc = cum[j] + t * Mathf.Sqrt(len2); }
            }
            return arc;
        }

        static void Normalise(float[] t)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < t.Length; i++) { if (t[i] < lo) lo = t[i]; if (t[i] > hi) hi = t[i]; }
            float span = hi - lo;
            for (int i = 0; i < t.Length; i++) t[i] = span > 1e-12f ? (t[i] - lo) / span : 0f;
        }

        static Vector3[] Resample(Vector3[] pts, int count)
        {
            var cum = new float[pts.Length];
            for (int i = 1; i < pts.Length; i++) cum[i] = cum[i - 1] + (pts[i] - pts[i - 1]).magnitude;
            float total = cum[pts.Length - 1];
            var output = new Vector3[count];
            int seg = 0;
            for (int j = 0; j < count; j++)
            {
                float s = total * j / (count - 1);
                while (seg < pts.Length - 2 && cum[seg + 1] < s) seg++;
                float len = cum[seg + 1] - cum[seg];
                float t = len > 1e-12f ? Mathf.Clamp01((s - cum[seg]) / len) : 0f;
                output[j] = Vector3.Lerp(pts[seg], pts[seg + 1], t);
            }
            return output;
        }
    }
}
