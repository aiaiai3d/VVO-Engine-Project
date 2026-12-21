using System;

namespace VVO.Core
{
    public enum MouthMode { Rest, Open, Moving, MovingWithWall }

    internal sealed class CryMouth
    {
        private readonly MouthMode mode;
        private readonly Action<int, double, double, double, double>? observe;
        private double jaw, velocity, tongue, lips;

        internal CryMouth(MouthMode mode, Action<int, double, double, double, double>? observe)
        {
            if (!Enum.IsDefined(typeof(MouthMode), mode)) throw new ArgumentOutOfRangeException(nameof(mode));
            this.mode = mode;
            this.observe = observe;
            if (mode == MouthMode.Open) jaw = tongue = lips = 1;
        }

        internal void Advance(int sample, double pressure, double[] areas, FixedTract tract)
        {
            if (mode == MouthMode.Moving || mode == MouthMode.MovingWithWall)
            {
                // Subglottal pressure is a proxy for effort, not pressure acting on the jaw.
                const double dt = 1.0 / AhSettings.SampleRate, omega = 23;
                double drive = Math.Min(1, Math.Max(0, (pressure - 200) / 900));
                velocity += dt * (omega * omega * (drive - jaw) - 2 * omega * velocity);
                jaw += dt * velocity;
                tongue += dt * (jaw - tongue) / 0.085;
                lips += dt * (jaw - lips) / 0.025;
            }
            // Cross sections in cm^2, with delayed tongue displacement and lip opening.
            areas[4] = 0.42 + 0.10 * jaw;
            areas[5] = 0.55 + 0.27 * jaw - 0.11 * (1 - tongue);
            areas[6] = 0.65 + 0.50 * jaw - 0.34 * (1 - tongue);
            areas[7] = 0.75 + 0.76 * jaw - 0.45 * (1 - tongue);
            areas[8] = 0.72 + 0.90 * jaw - 0.20 * (1 - tongue);
            areas[9] = 0.43 + 1.05 * jaw;
            areas[10] = 0.16 + 1.24 * lips;
            tract.UpdateMouth(areas, -0.94 + 0.19 * lips, mode == MouthMode.MovingWithWall);
            observe?.Invoke(sample, pressure, jaw, tongue, areas[10]);
        }
    }
}
