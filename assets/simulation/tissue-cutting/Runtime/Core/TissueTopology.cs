using System;
using System.Collections.Generic;
using System.Numerics;

namespace Nych.Tissue
{
    public sealed partial class TissueSurface
    {
        /// <summary>Copy an indexed, consistently wound, edge- and vertex-manifold triangle surface. Null pins = none. No automatic fracture line.</summary>
        public static TissueSurface FromTriangles(Vector3[] vertices, int[] triangles, int[] pinnedVertices, TissueSettings settings = null)
        { return new TissueSurface(vertices, triangles, pinnedVertices, null, new int[0], settings); }

        /// <summary>Author an optional seam: bankB[t] identifies the side whose indices will be rewritten; sites list ALL common bank vertices.</summary>
        public static TissueSurface FromBankedTriangles(Vector3[] vertices, int[] triangles, int[] pinnedVertices,
                                                       bool[] bankB, int[] sites, TissueSettings settings = null)
        {
            if (bankB == null) throw new ArgumentNullException("bankB");
            if (sites == null || sites.Length == 0) throw new ArgumentException("A banked mesh needs at least one seam.", "sites");
            return new TissueSurface(vertices, triangles, pinnedVertices, bankB, sites, settings);
        }

        TissueSurface(Vector3[] vertices, int[] triangles, int[] pins, bool[] bankB, int[] sites, TissueSettings settings)
        {
            if (vertices == null || vertices.Length < 3 || vertices.Length > 8192) throw new ArgumentException("Expected 3..8192 particles.", "vertices");
            if (triangles == null || triangles.Length < 3 || triangles.Length % 3 != 0 || triangles.Length / 3 > 16384) throw new ArgumentException("Expected 1..16384 triangles.", "triangles");
            if (sites.Length > vertices.Length || (bankB != null && bankB.Length != triangles.Length / 3)) throw new ArgumentException("Bank/seam size mismatch.");
            _count = vertices.Length;
            int capacity = _count + sites.Length;
            _p = new Vector3[capacity]; _rest = new Vector3[capacity]; _old = new Vector3[capacity]; _velocity = new Vector3[capacity];
            _mass = new float[capacity]; _invMass = new float[capacity]; _pinned = new bool[capacity];
            _tri = (int[])triangles.Clone(); _sites = (int[])sites.Clone(); _duplicate = new int[sites.Length];
            _cornerMass = new float[_tri.Length / 3];
            for (int i = 0; i < _count; ++i)
            {
                if (!InputInBounds(vertices[i])) throw new ArgumentException("Mesh coordinates must be finite, local metres in [-2,2].", "vertices");
                _p[i] = _rest[i] = vertices[i];
            }
            if (pins != null) foreach (int p in pins) { CheckId(p, _count, "pinnedVertices"); _pinned[p] = true; }
            var siteOf = new int[_count];
            var corners = new List<int>[sites.Length];
            for (int s = 0; s < _sites.Length; ++s)
            {
                int v = _sites[s]; CheckId(v, _count, "sites");
                if (siteOf[v] != 0 || _pinned[v]) throw new ArgumentException("Sites must be unique and cannot be pinned.", "sites");
                siteOf[v] = s + 1; corners[s] = new List<int>(); _duplicate[s] = -1;
            }
            var usedSides = new int[_count];
            var triangleKeys = new HashSet<ulong>();
            for (int t = 0; t < _cornerMass.Length; ++t)
            {
                int c = 3 * t;
                for (int i = c; i < c + 3; ++i)
                {
                    int id = _tri[i]; CheckId(id, _count, "triangles");
                    bool b = bankB != null && bankB[t]; usedSides[id] |= b ? 2 : 1;
                    if (b && siteOf[id] != 0) corners[siteOf[id] - 1].Add(i);
                }
                int a = _tri[c], b0 = _tri[c+1], d = _tri[c+2];
                Vector3 ab = _rest[b0] - _rest[a], ad = _rest[d] - _rest[a], bd = _rest[d] - _rest[b0];
                float maxEdge2 = Math.Max(ab.LengthSquared(), Math.Max(ad.LengthSquared(),bd.LengthSquared()));
                float minEdge2 = Math.Min(ab.LengthSquared(), Math.Min(ad.LengthSquared(),bd.LengthSquared()));
                float twiceArea = Vector3.Cross(ab, ad).Length();
                if (minEdge2 <= 1e-12f || twiceArea <= Math.Max(1e-12f, 1e-5f * maxEdge2)) throw new ArgumentException("Degenerate or ill-conditioned triangle.", "triangles");
                _cornerMass[t] = (SurfaceMassKgPerM2 / 6f) * twiceArea;
                int lo = Math.Min(a,Math.Min(b0,d)), hi = Math.Max(a,Math.Max(b0,d)), mid = a+b0+d-lo-hi;
                ulong key = ((ulong)(uint)lo << 32) | ((ulong)(uint)mid << 16) | (uint)hi;
                if (!triangleKeys.Add(key)) throw new ArgumentException("Duplicate triangle, including reversed copies.", "triangles");
            }
            for (int i = 0; i < _count; ++i)
            {
                if (usedSides[i] == 0) throw new ArgumentException("Unused vertex.", "vertices");
                if ((siteOf[i] != 0) != (usedSides[i] == 3)) throw new ArgumentException("Sites must agree exactly with the shared vertices of the two banks.", "sites");
            }
            _bankCorners = new int[sites.Length][];
            for (int s = 0; s < sites.Length; ++s) _bankCorners[s] = corners[s].ToArray();
            ApplySettings(settings ?? TissueSettings.FromPreset(TissuePreset.Balanced));
            BuildLinks(true, bankB, siteOf);
        }

        void SplitSite(int site)
        {
            // Preserve positions, velocity, stress-free reference geometry and existing grip identity. Never reset other particles.
            int from = _sites[site], to = _count++;
            _rest[to] = _rest[from]; _p[to] = _p[from]; _old[to] = _old[from]; _velocity[to] = _velocity[from];
            foreach (int c in _bankCorners[site]) _tri[c] = to;
            _duplicate[site] = to; ++_cuts;
            // Every force term is regenerated from the new indexed adjacency. No pre-cut diagonal, hinge, weld or rest tether survives across the gap.
            BuildLinks(false, null, null);
        }

        struct Edge { internal int C0, C1; }
        static int Next(int c) { return c % 3 == 2 ? c - 2 : c + 1; }
        static ulong EdgeKey(int a, int b) { return a < b ? ((ulong)(uint)a << 32) | (uint)b : ((ulong)(uint)b << 32) | (uint)a; }
        static int Root(int[] parent, int n) { while (n != parent[n]) { parent[n] = parent[parent[n]]; n = parent[n]; } return n; }
        static void Join(int[] parent, int a, int b) { a = Root(parent,a); b = Root(parent,b); if (a != b) parent[b] = a; }
        Link MakeLink(int a, int b) { return new Link { A = a, B = b, Rest = Vector3.Distance(_rest[a], _rest[b]) }; }

        void BuildLinks(bool validate, bool[] bankB, int[] siteOf)
        {
            // Insertion order from face/corner order, never dictionary enumeration: deterministic solver schedule.
            var keys = new Dictionary<ulong,int>(_tri.Length / 2);
            var edges = new List<Edge>(_tri.Length / 2);
            int[] fan = validate ? new int[_tri.Length] : null;
            if (validate) for (int c = 0; c < fan.Length; ++c) fan[c] = c;
            Array.Clear(_mass, 0, _count);
            int bent = 0;
            for (int c = 0; c < _tri.Length; ++c)
            {
                int a = _tri[c], b = _tri[Next(c)]; _mass[a] += _cornerMass[c / 3];
                ulong key = EdgeKey(a, b); int i;
                if (!keys.TryGetValue(key, out i)) { keys.Add(key,edges.Count); edges.Add(new Edge { C0 = c, C1 = -1 }); continue; }
                Edge e = edges[i];
                if (e.C1 >= 0 || _tri[e.C0] != b) throw new ArgumentException("Non-manifold edge or inconsistent triangle winding.", "triangles");
                e.C1 = c; edges[i] = e; ++bent;
                if (validate) { Join(fan,e.C0,Next(c)); Join(fan,Next(e.C0),c); }
            }
            if (validate)
            {
                var first = new int[_count];
                for (int c = 0; c < _tri.Length; ++c)
                {
                    int id = _tri[c], f = Root(fan,c) + 1;
                    if (first[id] != 0 && first[id] != f) throw new ArgumentException("Non-manifold vertex fan (bow-tie).", "triangles");
                    first[id] = f;
                }
            }
            var degree = bankB == null ? null : new int[_count];
            _stretch = new Link[edges.Count]; _bend = new Link[bent]; int h = 0;
            for (int i = 0; i < edges.Count; ++i)
            {
                Edge e = edges[i]; int a = _tri[e.C0], b = _tri[Next(e.C0)]; _stretch[i] = MakeLink(a,b);
                if (e.C1 < 0) continue;
                // Opposite-vertex distance over two adjacent faces = inexpensive bending/shear proxy, NOT a dihedral or shell law.
                _bend[h++] = MakeLink(_tri[Next(Next(e.C0))],_tri[Next(Next(e.C1))]);
                if (degree != null && bankB[e.C0 / 3] != bankB[e.C1 / 3]) { ++degree[a]; ++degree[b]; }
            }
            for (int i = 0; i < _count; ++i)
            {
                if (degree != null && ((siteOf[i] != 0 && degree[i] != 1 && degree[i] != 2) || (siteOf[i] == 0 && degree[i] != 0)))
                    throw new ArgumentException("Only non-branching shared edge seams are supported.", "sites");
                _invMass[i] = _pinned[i] ? 0f : 1f / _mass[i];
            }
        }
    }
}
