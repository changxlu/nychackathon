// Adaptation of solve_DistanceConstraint, Copyright (c) 2015-present, PositionBasedDynamics contributors (MIT).
// https://github.com/changxlu/PositionBasedDynamics/blob/10a70bc146a97873dc3c8fef372f5217e010542e/PositionBasedDynamics/XPBD.cpp
// License is reproduced in Documentation~/Core-XPBD-LICENSE.txt. Precompute alpha = compliance/(h*h).
using System;
using System.Numerics;

namespace Nych.Tissue
{
    // The same primitive drives all production links and the check against the upstream C++ vectors.
    internal static class DistanceProjection
    {
        internal static void Project(ref Vector3 p0, float w0, ref Vector3 p1, float w1,
                                     float rest, float alpha, ref float lambda)
        {
            Vector3 delta = p0 - p1;
            float d = delta.Length();
            float k = w0 + w1 + alpha;
            if (d <= 1e-6f || Math.Abs(k) <= 1e-6f) return;
            float dl = -((d - rest) + alpha * lambda) / k;
            lambda += dl;
            Vector3 update = delta * (dl / d);
            p0 += w0 * update;
            p1 -= w1 * update;
        }
    }
}
