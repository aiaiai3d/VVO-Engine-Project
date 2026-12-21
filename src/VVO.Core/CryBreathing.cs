using System;

namespace VVO.Core
{
    public readonly struct BreathSample
    {
        public readonly int Index;
        public readonly double PressurePa, AvailableMl, FlowMlPerSec, Stiffness;
        internal BreathSample(int index, double pressure, double available, double flow, double stiffness)
        {
            Index = index;
            PressurePa = pressure;
            AvailableMl = available;
            FlowMlPerSec = flow;
            Stiffness = stiffness;
        }
    }

    // Tidal volume budget, not total lung volume. Positive flow is outward.
    public sealed class CryBreathing
    {
        private const int Rate = AhSettings.SampleRate;
        public const int Exhale = Rate * 114 / 100, Inhale = Rate * 32 / 100;
        public const int Cycle = Exhale + Inhale;
        public const double MlPerKg = 6.5;
        private readonly double budget;
        private readonly bool varyTension;
        private readonly Action<BreathSample>? observe;
        private double available, missing, tension;
        internal int Length { get; }

        internal CryBreathing(double weightKg, int count, bool varyTension, Action<BreathSample>? observe)
        {
            AhSettings.Range(weightKg, 2.5, 4.5, nameof(weightKg));
            if (count < 1 || count > 8) throw new ArgumentOutOfRangeException(nameof(count));
            budget = available = weightKg * MlPerKg;
            Length = count * Cycle;
            this.varyTension = varyTension;
            this.observe = observe;
        }

        internal double Next(int index, TwoMassFolds folds, out double pressure)
        {
            int phase = index % Cycle;
            bool exhaling = phase < Exhale;
            // Fast recruitment followed by pressure loss as the reserve drains.
            // Relax the expiratory muscles before refilling. No output gain envelope.
            double release = Math.Min(1, Math.Max(0, (Exhale - phase) / (0.40 * Rate)));
            double effort = (1 - Math.Exp(-phase / (0.012 * Rate))) * release * release * (3 - 2 * release);
            pressure = 1800 * effort * available / budget;
            tension += (pressure / 1800 - tension) / (Rate * 0.052);
            double stiffness = varyTension ? 0.80 + 0.70 * tension : 1;
            double outward = folds.Next(pressure, stiffness) * 1e6;
            double flow;
            if (exhaling)
            {
                flow = Math.Min(outward, available * Rate);
                available = Math.Max(0, available - flow / Rate);
            }
            else
            {
                if (phase == Exhale) missing = budget - available;
                double u = (phase - Exhale + 1.0) / Inhale;
                double next = budget - missing * 0.5 * (1 + Math.Cos(Math.PI * u));
                flow = (available - next) * Rate;
                available = next;
            }
            observe?.Invoke(new BreathSample(index, pressure, available, flow, stiffness));
            // Refill silently; the resonator and articulators continue to settle.
            return exhaling ? flow : 0;
        }
    }
}
