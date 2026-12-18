using System;

namespace VVO.Core
{
    /// <summary>Output-path diagnostic only. This is NOT a vocal model.</summary>
    public static class DiagnosticTone
    {
        public static float[] Generate(int sampleRate = 48000, double seconds = 2.0,
            double frequency = 220.0, double amplitude = 0.1)
        {
            if (sampleRate < 8000 || sampleRate > 192000)
                throw new ArgumentOutOfRangeException(nameof(sampleRate));
            if (!Finite(seconds) || seconds < 0.02 || seconds > 60)
                throw new ArgumentOutOfRangeException(nameof(seconds));
            if (!Finite(frequency) || frequency <= 0 || frequency >= sampleRate / 2.0)
                throw new ArgumentOutOfRangeException(nameof(frequency));
            if (!Finite(amplitude) || amplitude < 0 || amplitude > 0.25)
                throw new ArgumentOutOfRangeException(nameof(amplitude));

            var samples = new float[(int)Math.Round(sampleRate * seconds)];
            int fade = Math.Min((int)(sampleRate * 0.02), samples.Length / 2);
            for (int i = 0; i < samples.Length; i++)
            {
                double envelope = Math.Min(1.0, Math.Min(i, samples.Length - 1 - i) / (double)fade);
                samples[i] = (float)(amplitude * envelope * Math.Sin(2 * Math.PI * frequency * i / sampleRate));
            }
            return samples;
        }

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
