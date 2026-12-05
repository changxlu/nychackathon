// Pure C#. No UnityEngine references. Generates the feedback tones as mono PCM (unity/docs/feedback.md,
// "Core/ToneSynth.cs"). Every sound is generated here: no downloaded audio. Training only, not for clinical use.
using System;

namespace SurgSim.Feedback
{
    /// <summary>
    /// Click-free tone pulses. Each pulse ramps linearly from exactly 0 (attack) and back to exactly 0 (release),
    /// so the first and last sample of every pulse is 0; gaps between pulses are 0. Phase is accumulated sample by
    /// sample, so a frequency sweep has no jumps. Noise comes from a fixed-seed LCG: the same spec and rate always
    /// give the same samples. Spec values are clamped here as well, because a spec may not have passed through
    /// FeedbackConfig.Parse. Render allocates its result; callers cache it (it is not meant to run per frame).
    /// </summary>
    public static class ToneSynth
    {
        public const int MaxSamples = 288000;

        private const int MinRate = 8000;
        private const int MaxRate = 192000;
        private const double SquareScale = 0.6;
        private const uint NoiseSeed = 0x5EED1234u;
        private const double TwoPi = 2.0 * Math.PI;

        private static readonly float[] Empty = new float[0];

        // Clamped copy of a ToneSpec (ranges from the ToneSpec field comments in feedback.md).
        private struct Shape
        {
            public Waveform Wave;
            public double FreqHz;
            public double FreqEndHz;   // 0 = no sweep
            public double DurationS;
            public double Volume;
            public double AttackS;
            public double ReleaseS;
            public int Repeats;
            public double GapS;
        }

        /// <summary>Repeats*DurationS + (Repeats-1)*GapS after clamping; 0 for null.</summary>
        public static double TotalDurationS(ToneSpec spec)
        {
            if (spec == null) return 0;
            Shape s = Clean(spec);
            return Total(s);
        }

        /// <summary>
        /// Mono PCM, every value in [-Volume, +Volume]. Length = round(TotalDurationS * sampleRate) (midpoint away
        /// from zero), capped at MaxSamples. Empty for a null spec, a rate outside 8000..192000, or zero length.
        /// Never throws.
        /// </summary>
        public static float[] Render(ToneSpec spec, int sampleRate)
        {
            try
            {
                return RenderCore(spec, sampleRate);
            }
            catch (Exception)
            {
                return Empty;
            }
        }

        private static float[] RenderCore(ToneSpec spec, int sampleRate)
        {
            if (spec == null || sampleRate < MinRate || sampleRate > MaxRate) return Empty;

            Shape s = Clean(spec);
            double rate = sampleRate;
            long full = RoundToLong(Total(s) * rate);
            if (full <= 0) return Empty;
            int length = full > MaxSamples ? MaxSamples : (int)full;
            var output = new float[length];

            // Largest float that does not exceed Volume, so the float result never overshoots the bound.
            float limit = (float)s.Volume;
            if (limit > s.Volume) limit = (float)(s.Volume * 0.9999998);
            if (!(limit > 0f)) return output;   // silent tone: all zeros, still full length

            int attackN = Math.Max(1, (int)RoundToLong(s.AttackS * rate));
            int releaseN = Math.Max(1, (int)RoundToLong(s.ReleaseS * rate));
            double period = s.DurationS + s.GapS;
            bool sweep = s.FreqEndHz > 0;
            uint rng = NoiseSeed;

            for (int k = 0; k < s.Repeats; k++)
            {
                long start = RoundToLong(k * period * rate);
                long end = k == s.Repeats - 1 ? full : RoundToLong((k * period + s.DurationS) * rate);
                if (end > full) end = full;
                if (start >= length) break;
                if (end <= start) continue;

                // The sweep runs across the nominal pulse; the envelope closes at the cap if the pulse is cut,
                // so even a truncated pulse ends on an exact 0.
                long nominal = end - start;
                int n = (int)((end < length ? end : length) - start);
                double sweepDen = nominal > 1 ? nominal - 1 : 1;
                double phase = 0;   // cycles, kept in [0, 1)

                for (int i = 0; i < n; i++)
                {
                    double w;
                    if (s.Wave == Waveform.Noise)
                    {
                        unchecked { rng = rng * 1664525u + 1013904223u; }
                        w = (rng >> 8) * (2.0 / 16777216.0) - 1.0;   // top 24 bits -> [-1, 1)
                    }
                    else
                    {
                        w = Oscillator(s.Wave, phase);
                        double f = sweep ? s.FreqHz + (s.FreqEndHz - s.FreqHz) * (i / sweepDen) : s.FreqHz;
                        phase += f / rate;
                        phase -= Math.Floor(phase);
                    }

                    double env = 1.0;
                    double a = (double)i / attackN;
                    if (a < env) env = a;
                    double r = (double)(n - 1 - i) / releaseN;
                    if (r < env) env = r;
                    if (!(env > 0)) continue;   // leaves an exact +0 (first and last sample of the pulse)

                    float v = (float)(s.Volume * env * w);
                    if (v > limit) v = limit;
                    else if (v < -limit) v = -limit;
                    else if (float.IsNaN(v)) v = 0f;
                    output[start + i] = v;
                }
            }
            return output;
        }

        // Phase in cycles [0, 1). Every waveform is in [-1, 1] and starts at 0 for phase 0.
        private static double Oscillator(Waveform wave, double phase)
        {
            switch (wave)
            {
                case Waveform.Triangle:
                    if (phase < 0.25) return 4.0 * phase;
                    if (phase < 0.75) return 2.0 - 4.0 * phase;
                    return 4.0 * phase - 4.0;
                case Waveform.Square:
                    return phase < 0.5 ? SquareScale : -SquareScale;
                default:
                    return Math.Sin(TwoPi * phase);
            }
        }

        private static Shape Clean(ToneSpec spec)
        {
            var s = new Shape();
            switch (spec.Wave)
            {
                case Waveform.Triangle: s.Wave = Waveform.Triangle; break;
                case Waveform.Square: s.Wave = Waveform.Square; break;
                case Waveform.Noise: s.Wave = Waveform.Noise; break;
                default: s.Wave = Waveform.Sine; break;
            }
            s.FreqHz = Clamp(spec.FreqHz, 40, 8000);
            s.FreqEndHz = spec.FreqEndHz > 0 ? Clamp(spec.FreqEndHz, 40, 8000) : 0;   // NaN or <= 0: no sweep
            s.DurationS = Clamp(spec.DurationS, 0.005, 1.0);
            s.Volume = Clamp(spec.Volume, 0, 1);
            s.AttackS = Clamp(spec.AttackS, 0, s.DurationS);
            s.ReleaseS = Clamp(spec.ReleaseS, 0, s.DurationS);
            double ar = s.AttackS + s.ReleaseS;
            if (ar > s.DurationS)
            {
                double scale = s.DurationS / ar;
                s.AttackS *= scale;
                s.ReleaseS *= scale;
            }
            s.Repeats = spec.Repeats < 1 ? 1 : (spec.Repeats > 4 ? 4 : spec.Repeats);
            s.GapS = Clamp(spec.GapS, 0, 0.5);
            return s;
        }

        private static double Total(Shape s)
        {
            return s.Repeats * s.DurationS + (s.Repeats - 1) * s.GapS;
        }

        // NaN goes to the lower bound.
        private static double Clamp(double x, double lo, double hi)
        {
            if (double.IsNaN(x) || x < lo) return lo;
            if (x > hi) return hi;
            return x;
        }

        private static long RoundToLong(double x)
        {
            if (!(x > 0)) return 0;
            if (x > 1e12) return (long)1e12;
            return (long)Math.Round(x, MidpointRounding.AwayFromZero);
        }
    }
}
