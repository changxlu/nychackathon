// STUB (T1 step 0): public surface only, bodies are filled in next.
using System;

namespace SurgSim.Contact
{
    public static class JawStops
    {
        public const double MaxJawAngleDeg = 25.0;

        public static double GapAtAngle(double hingeDistanceM, double perJawDeg) { throw new NotImplementedException(); }
        public static bool TryStopAngle(double hingeDistanceM, double thicknessM, out double perJawDeg) { throw new NotImplementedException(); }
        public static double JawToDegrees(double jaw01) { throw new NotImplementedException(); }
        public static double DegreesToJaw(double perJawDeg) { throw new NotImplementedException(); }
        public static double PlaneMargin(double hingeDistanceM, double perJawDeg, double perColliderOffsetM) { throw new NotImplementedException(); }
        public static bool TryEnvelopeTangentAngle(double hingeDistanceM, double perColliderOffsetM, out double perJawDeg) { throw new NotImplementedException(); }
    }
}
