// Pure C#. No UnityEngine references, so it can be tested outside Unity.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace SurgSim
{
    /// <summary>
    /// Triangulates the convex hull of a small point set. Owner A's proxy file lists each jaw body as
    /// hull points without faces; a MeshCollider needs a mesh, so the faces are rebuilt here.
    ///
    /// Brute force (every point triple is tested as a supporting plane), which is exact and fast
    /// enough for the tens of points a proxy body has. Coplanar points become one polygon and are
    /// fan-triangulated, so a hull whose points are all corners gets exactly 2 * points - 4 triangles.
    /// Runs once per body at load, never per frame.
    /// </summary>
    public static class ToolModelHull
    {
        /// <summary>Unity's convex MeshCollider limit, and the most points this accepts.</summary>
        public const int MaxPoints = 255;

        /// <summary>Plane tolerance as a fraction of the point set's bounding-box diagonal.</summary>
        public const double RelativeTolerance = 1e-6;

        /// <summary>
        /// xyz holds x,y,z per point (any length unit). Returns three indices per triangle, wound so that
        /// cross(p1 - p0, p2 - p0) points out of the hull, or null with error set. Reflecting one axis
        /// of the input before the call gives outward triangles for the reflected hull; no winding
        /// swap is needed afterwards.
        /// </summary>
        public static int[] Triangulate(double[] xyz, out string error)
        {
            error = null;
            if (xyz == null || xyz.Length % 3 != 0) { error = "point list is not x,y,z triples"; return null; }
            int n = xyz.Length / 3;
            if (n < 4) { error = "a hull needs at least 4 points, got " + n.ToString(CultureInfo.InvariantCulture); return null; }
            if (n > MaxPoints) { error = n.ToString(CultureInfo.InvariantCulture) + " points, the convex collider limit is " + MaxPoints.ToString(CultureInfo.InvariantCulture); return null; }

            // Work in a frame where the bounding-box diagonal is 1, so the tolerances do not depend on units.
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            double cx = 0, cy = 0, cz = 0;
            for (int i = 0; i < n; i++)
            {
                double x = xyz[i * 3], y = xyz[i * 3 + 1], z = xyz[i * 3 + 2];
                if (double.IsNaN(x) || double.IsNaN(y) || double.IsNaN(z) || double.IsInfinity(x) || double.IsInfinity(y) || double.IsInfinity(z))
                {
                    error = "point " + i.ToString(CultureInfo.InvariantCulture) + " is not a finite number";
                    return null;
                }
                if (x < minX) minX = x; if (y < minY) minY = y; if (z < minZ) minZ = z;
                if (x > maxX) maxX = x; if (y > maxY) maxY = y; if (z > maxZ) maxZ = z;
                cx += x; cy += y; cz += z;
            }
            cx /= n; cy /= n; cz /= n;
            double diag = Math.Sqrt((maxX - minX) * (maxX - minX) + (maxY - minY) * (maxY - minY) + (maxZ - minZ) * (maxZ - minZ));
            if (!(diag > 0)) { error = "all points coincide"; return null; }

            var p = new double[n * 3];
            for (int i = 0; i < n; i++)
            {
                p[i * 3] = (xyz[i * 3] - cx) / diag;
                p[i * 3 + 1] = (xyz[i * 3 + 1] - cy) / diag;
                p[i * 3 + 2] = (xyz[i * 3 + 2] - cz) / diag;
            }
            // The centroid of the points is now the origin and lies inside the hull.

            var seen = new HashSet<string>();
            var triangles = new List<int>();
            var on = new List<int>();
            var angles = new List<KeyValuePair<double, int>>();
            var key = new System.Text.StringBuilder();

            for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
            for (int k = j + 1; k < n; k++)
            {
                double ax = p[i * 3], ay = p[i * 3 + 1], az = p[i * 3 + 2];
                double ux = p[j * 3] - ax, uy = p[j * 3 + 1] - ay, uz = p[j * 3 + 2] - az;
                double vx = p[k * 3] - ax, vy = p[k * 3 + 1] - ay, vz = p[k * 3 + 2] - az;
                double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (len < 1e-9) continue; // the three points are on one line, or too close to it to define a plane
                nx /= len; ny /= len; nz /= len;
                double d = nx * ax + ny * ay + nz * az;
                if (d < 0) { nx = -nx; ny = -ny; nz = -nz; d = -d; } // normal away from the centroid (the origin)

                // A hull face has every point on or behind its plane.
                bool face = true;
                on.Clear();
                for (int m = 0; m < n; m++)
                {
                    double s = nx * p[m * 3] + ny * p[m * 3 + 1] + nz * p[m * 3 + 2] - d;
                    if (s > RelativeTolerance) { face = false; break; }
                    if (s >= -RelativeTolerance) on.Add(m);
                }
                if (!face) continue;

                key.Length = 0;
                for (int m = 0; m < on.Count; m++) key.Append(on[m].ToString(CultureInfo.InvariantCulture)).Append(',');
                if (!seen.Add(key.ToString())) continue; // this polygon was already found through another triple

                // Order the polygon's points counter-clockwise about the outward normal, then fan.
                double fx = 0, fy = 0, fz = 0;
                for (int m = 0; m < on.Count; m++) { fx += p[on[m] * 3]; fy += p[on[m] * 3 + 1]; fz += p[on[m] * 3 + 2]; }
                fx /= on.Count; fy /= on.Count; fz /= on.Count;
                double rx = Math.Abs(nx) < 0.9 ? 1 : 0, ry = Math.Abs(nx) < 0.9 ? 0 : 1; // any direction not along the normal
                double e1x = ny * 0 - nz * ry, e1y = nz * rx - nx * 0, e1z = nx * ry - ny * rx; // e1 = n x r
                double e1 = Math.Sqrt(e1x * e1x + e1y * e1y + e1z * e1z);
                e1x /= e1; e1y /= e1; e1z /= e1;
                double e2x = ny * e1z - nz * e1y, e2y = nz * e1x - nx * e1z, e2z = nx * e1y - ny * e1x; // e2 = n x e1
                angles.Clear();
                for (int m = 0; m < on.Count; m++)
                {
                    double dx = p[on[m] * 3] - fx, dy = p[on[m] * 3 + 1] - fy, dz = p[on[m] * 3 + 2] - fz;
                    angles.Add(new KeyValuePair<double, int>(
                        Math.Atan2(dx * e2x + dy * e2y + dz * e2z, dx * e1x + dy * e1y + dz * e1z), on[m]));
                }
                angles.Sort(CompareAngle);
                for (int t = 1; t + 1 < angles.Count; t++)
                {
                    triangles.Add(angles[0].Value);
                    triangles.Add(angles[t].Value);
                    triangles.Add(angles[t + 1].Value);
                }
            }

            if (triangles.Count < 12) { error = "the points lie in one plane or on one line"; return null; }
            return triangles.ToArray();
        }

        static int CompareAngle(KeyValuePair<double, int> a, KeyValuePair<double, int> b)
        {
            int c = a.Key.CompareTo(b.Key);
            return c != 0 ? c : a.Value.CompareTo(b.Value);
        }

        /// <summary>Signed volume enclosed by the triangles (positive when they face outward), in input units cubed.</summary>
        public static double Volume(double[] xyz, int[] triangles)
        {
            if (xyz == null || triangles == null) return 0;
            double v = 0;
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int a = triangles[t] * 3, b = triangles[t + 1] * 3, c = triangles[t + 2] * 3;
                v += (xyz[a] * (xyz[b + 1] * xyz[c + 2] - xyz[b + 2] * xyz[c + 1])
                    - xyz[a + 1] * (xyz[b] * xyz[c + 2] - xyz[b + 2] * xyz[c])
                    + xyz[a + 2] * (xyz[b] * xyz[c + 1] - xyz[b + 1] * xyz[c])) / 6.0;
            }
            return v;
        }
    }
}
