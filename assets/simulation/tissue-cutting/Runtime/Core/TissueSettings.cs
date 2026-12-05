using System;

namespace Nych.Tissue
{
    public enum TissuePreset { Firm, Balanced, Soft }

    /// <summary>Synthetic numerical controls, not calibrated tissue properties. Copy into a surface via ApplySettings.</summary>
    [Serializable]
    public sealed class TissueSettings
    {
        // Inverse distance stiffness: metres/newton. Zero = hard projection.
        public float StretchCompliance = 0.018f;
        public float BendCompliance = 0.12f;
        public float GripCompliance = 0.032f;
        // Velocity is multiplied by exp(-DampingPerSecond*h) every fixed substep.
        public float DampingPerSecond = 14f;
        public int Iterations = 6;

        public static TissueSettings FromPreset(TissuePreset preset)
        {
            var s = new TissueSettings();
            switch (preset)
            {
                case TissuePreset.Firm: s.StretchCompliance = 0.002f; break;
                case TissuePreset.Balanced: break;
                case TissuePreset.Soft: s.StretchCompliance = 0.12f; break;
                default: throw new ArgumentOutOfRangeException("preset");
            }
            return s;
        }

        internal TissueSettings CheckedCopy()
        {
            return new TissueSettings {
                StretchCompliance = Check(StretchCompliance, 0f, 2f, "StretchCompliance"),
                BendCompliance = Check(BendCompliance, 0f, 5f, "BendCompliance"),
                GripCompliance = Check(GripCompliance, 0f, 2f, "GripCompliance"),
                DampingPerSecond = Check(DampingPerSecond, 0f, 60f, "DampingPerSecond"),
                Iterations = Iterations >= 1 && Iterations <= 16 ? Iterations : throw new ArgumentOutOfRangeException("Iterations", "Use 1 to 16 iterations.")
            };
        }

        static float Check(float x, float min, float max, string name)
        {
            if (!(x >= min && x <= max)) throw new ArgumentOutOfRangeException(name, "Outside synthetic solver range.");
            return x;
        }
    }
}
