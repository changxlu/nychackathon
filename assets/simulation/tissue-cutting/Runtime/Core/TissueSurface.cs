using System;
using System.Numerics;

namespace Nych.Tissue
{
    /// <summary>Single-threaded, elastic triangular surface in local metres, with optional authored fracture sites.</summary>
    public sealed partial class TissueSurface
    {
        public const float FixedStepSeconds = 1f / 240f;
        public const int MaxSubstepsPerCall = 8;
        public const float MaxContactToleranceM = 0.0015f;
        public const float MaxCutOpen01 = 0.35f;
        public const float SurfaceMassKgPerM2 = 100f; // artificial effective mass; not biological density
        const double H = 1d / 240d;
        const float MaxParticleSpeed = 0.6f, MaxGripSpeed = 0.30f, MaxCaptureOffset = 0.004f;

        readonly Vector3[] _p, _rest, _old, _velocity;
        readonly float[] _invMass, _mass;
        readonly bool[] _pinned;
        readonly int[] _tri, _sites, _duplicate;
        readonly int[][] _bankCorners;
        readonly float[] _cornerMass;
        int _count, _cuts;
        struct Link { internal int A, B; internal float Rest, Lambda; }
        Link[] _stretch, _bend;
        struct Grip { internal bool Active; internal int Id; internal Vector3 Offset, Goal, Following; internal float Lambda; }
        readonly Grip[] _grips = new Grip[2];
        TissueSettings _settings;
        float _alphaStretch, _alphaBend, _alphaGrip, _drag;
        double _accumulator;

        public int VertexCount { get { return _count; } }
        public int TriangleCount { get { return _tri.Length / 3; } }
        public int TopologyVersion { get { return _cuts; } }
        public int SeamSiteCount { get { return _sites.Length; } }
        public int CutSiteCount { get { return _cuts; } }
        public int StretchConstraintCount { get { return _stretch.Length; } }
        public int BendConstraintCount { get { return _bend.Length; } }
        public int GripCount { get { return (_grips[0].Active ? 1 : 0) + (_grips[1].Active ? 1 : 0); } }
        public int LastSubsteps { get; private set; }
        public double DroppedSeconds { get; private set; }
        public long TotalSubsteps { get; private set; }

        public Vector3 Position(int vertex) { CheckId(vertex, _count, "vertex"); return _p[vertex]; }
        public Vector3 RestPosition(int vertex) { CheckId(vertex, _count, "vertex"); return _rest[vertex]; }
        public float MassKg(int vertex) { CheckId(vertex, _count, "vertex"); return _mass[vertex]; }
        public bool IsPinned(int vertex) { CheckId(vertex, _count, "vertex"); return _pinned[vertex]; }
        public int Index(int triangleCorner) { CheckId(triangleCorner, _tri.Length, "triangleCorner"); return _tri[triangleCorner]; }
        public bool IsCut(int site) { CheckId(site, _sites.Length, "site"); return _duplicate[site] >= 0; }
        public Vector3 SeamPosition(int site) { CheckId(site, _sites.Length, "site"); return _p[_sites[site]]; }
        public int BankVertex(int site, bool secondBank)
        {
            CheckId(site, _sites.Length, "site");
            return secondBank && _duplicate[site] >= 0 ? _duplicate[site] : _sites[site];
        }
        static void CheckId(int id, int count, string name)
        { if ((uint)id >= (uint)count) throw new ArgumentOutOfRangeException(name); }
        static bool InputInBounds(Vector3 v)
        { return Math.Abs(v.X) <= 2f && Math.Abs(v.Y) <= 2f && Math.Abs(v.Z) <= 2f; }
        static Vector3 Limit(Vector3 v, float maximum)
        {
            float d2 = v.LengthSquared();
            return d2 > maximum * maximum ? v * (maximum / (float)Math.Sqrt(d2)) : v;
        }

        public void ApplySettings(TissueSettings settings)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            var copy = settings.CheckedCopy(); // all or nothing
            _settings = copy;
            float invH2 = 1f / (FixedStepSeconds * FixedStepSeconds);
            _alphaStretch = copy.StretchCompliance * invH2;
            _alphaBend = copy.BendCompliance * invH2;
            _alphaGrip = copy.GripCompliance * invH2;
            _drag = (float)Math.Exp(-copy.DampingPerSecond * H);
        }

        /// <summary>Capture only after host has established two-sided finite grasper contact. One distinct free vertex per hand.</summary>
        public bool TryAttach(int hand, int vertex, Vector3 target)
        {
            if ((uint)hand >= 2 || (uint)vertex >= (uint)_count || _grips[hand].Active || _pinned[vertex] || !InputInBounds(target)) return false;
            if (_grips[1 - hand].Active && _grips[1 - hand].Id == vertex) return false;
            Vector3 offset = _p[vertex] - target;
            if (offset.LengthSquared() > MaxCaptureOffset * MaxCaptureOffset) return false;
            _grips[hand] = new Grip { Active = true, Id = vertex, Offset = offset, Goal = _p[vertex], Following = _p[vertex] };
            return true;
        }
        public void MoveGrip(int hand, Vector3 target)
        {
            if ((uint)hand < 2 && _grips[hand].Active && InputInBounds(target)) _grips[hand].Goal = target + _grips[hand].Offset;
        }
        public void Release(int hand) { if ((uint)hand < 2) _grips[hand] = new Grip(); }

        /// <summary>Advance fixed 1/240 s substeps. Drop excess frame time instead of a spiral of death. No heap allocation during Step.</summary>
        public void Step(float seconds)
        {
            LastSubsteps = 0;
            if (!(seconds > 0f) || float.IsInfinity(seconds)) return;
            double accepted = Math.Min((double)seconds, H * MaxSubstepsPerCall);
            DroppedSeconds += (double)seconds - accepted;
            _accumulator += accepted;
            while (_accumulator + 1e-12 >= H && LastSubsteps < MaxSubstepsPerCall)
            {
                Substep(); ++LastSubsteps; ++TotalSubsteps;
                _accumulator = Math.Max(0d, _accumulator - H);
            }
        }

        void Substep()
        {
            for (int i = 0; i < _count; ++i)
            {
                _old[i] = _p[i];
                if (!_pinned[i]) _p[i] += _velocity[i] * (FixedStepSeconds * _drag);
            }
            for (int g = 0; g < 2; ++g) if (_grips[g].Active)
            {
                _grips[g].Following += Limit(_grips[g].Goal - _grips[g].Following, MaxGripSpeed * FixedStepSeconds);
                _grips[g].Lambda = 0f;
            }
            // Reset multipliers ONCE per fixed step, not once per projection. Alternate iteration direction.
            for (int i = 0; i < _stretch.Length; ++i) _stretch[i].Lambda = 0f;
            for (int i = 0; i < _bend.Length; ++i) _bend[i].Lambda = 0f;
            for (int pass = 0; pass < _settings.Iterations; ++pass)
            {
                bool reverse = (pass & 1) != 0;
                SolveLinks(_stretch, _alphaStretch, reverse);
                SolveLinks(_bend, _alphaBend, reverse);
                for (int g = 0; g < 2; ++g) if (_grips[g].Active)
                {
                    int id = _grips[g].Id;
                    Vector3 endpoint = _grips[g].Following;
                    DistanceProjection.Project(ref _p[id], _invMass[id], ref endpoint, 0f, 0f, _alphaGrip, ref _grips[g].Lambda);
                }
            }
            for (int i = 0; i < _count; ++i)
                _velocity[i] = _pinned[i] ? Vector3.Zero : Limit((_p[i] - _old[i]) / FixedStepSeconds, MaxParticleSpeed);
        }
        void SolveLinks(Link[] links, float alpha, bool reverse)
        {
            int n = links.Length, i = reverse ? n - 1 : 0, step = reverse ? -1 : 1;
            for (int k = 0; k < n; ++k, i += step)
            {
                int a = links[i].A, b = links[i].B;
                DistanceProjection.Project(ref _p[a], _invMass[a], ref _p[b], _invMass[b], links[i].Rest, alpha, ref links[i].Lambda);
            }
        }

        /// <summary>Host supplies closest points on both active finite polygons and the same material points at the previous jaw poses.</summary>
        public bool TryCut(int site, float previousOpen01, float open01, Vector3 previousLeft, Vector3 previousRight,
                           Vector3 left, Vector3 right, float toleranceM)
        {
            if ((uint)site >= (uint)_sites.Length || _duplicate[site] >= 0) return false;
            if (!(previousOpen01 <= 1f && open01 >= 0f && open01 <= MaxCutOpen01 && previousOpen01 - open01 > 1e-5f)) return false;
            if (!(toleranceM > 0 && toleranceM <= MaxContactToleranceM) || !InputInBounds(left) || !InputInBounds(right) ||
                !InputInBounds(previousLeft) || !InputInBounds(previousRight)) return false;
            Vector3 p = _p[_sites[site]];
            float r2 = toleranceM * toleranceM;
            if (Vector3.DistanceSquared(left, p) > r2 || Vector3.DistanceSquared(right, p) > r2) return false;
            Vector3 span = right - left, oldSpan = previousRight - previousLeft;
            // Rigid tool translation/rotation is not a closing stroke: actual witness distance must shorten.
            if (!(oldSpan.Length() - span.Length() > 2e-6f)) return false;
            if (Vector3.DistanceSquared(previousLeft,left) > 0.04f*0.04f || Vector3.DistanceSquared(previousRight,right) > 0.04f*0.04f) return false;
            // Require the same sample between current opposing witnesses (not two hits on one side).
            // If the witnesses actually coincide, require near-coincidence with the site too.
            float span2 = span.LengthSquared();
            if (span2 < 1e-12f) { if (Vector3.DistanceSquared(p,left) > 1e-12f) return false; }
            else
            {
                float along = Vector3.Dot(p - left, span) / span2;
                if (along < -1e-4f || along > 1.0001f) return false;
            }
            SplitSite(site);
            return true;
        }
    }
}
