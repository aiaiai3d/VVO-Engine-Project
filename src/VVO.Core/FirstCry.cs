using System;

namespace VVO.Core
{
    // One synthetic expiratory effort. Volumes are the available reserve, not total lung capacity.
    public static class FirstCry
    {
        public const double ReserveMl = 32;
        public const double FoldScale = 0.32;

        public static AhResult Render(double effort, bool shortTract = true,
            Action<int, double, double, double>? observe = null)
            => Simulate(effort, shortTract, observe, null);

        public static AhResult RenderMouth(double effort, MouthMode mode,
            Action<int, double, double, double, double>? observe = null)
            => Simulate(effort, true, null, new CryMouth(mode, observe));

        public static AhResult RenderBreaths(bool varyTension = false, int count = 3,
            double weightKg = 3.2, Action<BreathSample>? observe = null)
            => Simulate(0, true, null, new CryMouth(MouthMode.Moving, null),
                new CryBreathing(weightKg, count, varyTension, observe));

        private static AhResult Simulate(double effort, bool shortTract,
            Action<int, double, double, double>? observe, CryMouth? mouth, CryBreathing? breaths = null)
        {
            AhSettings.Range(effort, 0, 1.6, nameof(effort));
            const int rate = AhSettings.SampleRate;
            var folds = new TwoMassFolds(1, 12, FoldScale);
            // Same smooth flare for both lengths. No vowel target or articulation sequence.
            var areas = new double[shortTract ? 11 : 24];
            for (int i = 0; i < areas.Length; i++)
            {
                double u = i / (areas.Length - 1.0);
                areas[i] = 0.22 + 0.68 * u * u * (3 - 2 * u);
            }
            var tract = new FixedTract(new AhSettings(), areas);
            var dry = new float[breaths?.Length ?? 2 * rate];
            var source = new float[dry.Length];
            double reserve = ReserveMl, activation = 0, lastFlow = 0, lastLip = 0;
            const double complianceMlPerPa = 0.032;
            for (int i = 0; i < dry.Length; i++)
            {
                double pressure, flow;
                if (breaths != null)
                    flow = breaths.Next(i, folds, out pressure);
                else
                {
                    bool pushing = i < 1.35 * rate;
                    double target = pushing ? effort : 0;
                    activation += (target - activation) / (rate * (pushing ? 0.055 : 0.065));
                    pressure = activation * reserve / complianceMlPerPa;
                    flow = Math.Min(folds.Next(pressure) * 1e6, reserve * rate);
                    observe?.Invoke(i, pressure, reserve, flow);
                    reserve = Math.Max(0, reserve - flow / rate);
                }
                mouth?.Advance(i, pressure, areas, tract);
                double lip = tract.TickFlow(flow * 1e-6);
                dry[i] = (float)(lip - lastLip);
                source[i] = (float)((flow - lastFlow) * 1e-6);
                lastFlow = flow;
                lastLip = lip;
            }
            return new AhResult(dry, source, TwoMassVoice.Normalize(dry, 0.13),
                TwoMassVoice.Normalize(source, 0.13));
        }
    }
}
