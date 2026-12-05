// STUB (T1 step 0): public surface only, bodies are filled in next.
using System;

namespace SurgSim.Contact
{
    public struct GripTolerance
    {
        public double MinCos;
        public double PlaneTolM;
        public double EdgeTolM;

        public static GripTolerance Strict
        {
            get { GripTolerance t; t.MinCos = 1.0 - 1e-8; t.PlaneTolM = 2e-9; t.EdgeTolM = 2e-9; return t; }
        }

        public static GripTolerance Engine
        {
            get { GripTolerance t; t.MinCos = 0.999; t.PlaneTolM = 0.001; t.EdgeTolM = 0.0; return t; }
        }
    }

    public static class GripClassifier
    {
        public static bool PointInLoop(double x, double z, double[] loopX, double[] loopZ, double edgeTolM) { throw new NotImplementedException(); }

        public static bool IsGoldHit(GoldPatch patch, double px, double py, double pz,
            double snx, double sny, double snz, GripTolerance tol) { throw new NotImplementedException(); }

        public static bool IsGoldHit(GoldPatch patch, double px, double py, double pz,
            double fnx, double fny, double fnz, double snx, double sny, double snz, GripTolerance tol) { throw new NotImplementedException(); }

        public static bool IsGoldHitFacetOnly(GoldPatch patch, double px, double py, double pz,
            double fnx, double fny, double fnz, GripTolerance tol) { throw new NotImplementedException(); }

        public static GoldPatch Classify(GrasperContactReference reference, string bodyId, double px, double py, double pz,
            double snx, double sny, double snz, GripTolerance tol) { throw new NotImplementedException(); }
    }
}
