using System;

namespace VVO.Core
{
    // Symmetric two-mass experiment. SI units, lateral displacements relative to rest.
    public sealed class TwoMassFolds
    {
        private const double Length = 0.014;
        private readonly double stiffness, dt, scale;
        private readonly int steps;
        private double x, y, vx, vy;
        public double LowerGap => scale * (0.00018 + x);
        public double UpperGap => scale * (0.00014 + y);
        public double Area => 2 * Length * scale * Math.Max(0, Math.Min(LowerGap, UpperGap));

        public TwoMassFolds(double stiffnessScale = 1, int substeps = 4) : this(stiffnessScale, substeps, 1) { }

        // Similar geometry: mass ~ s^3, stiffness ~ s, damping and driving force ~ s^2.
        // Integrate in reference coordinates with time t/s, then scale both aperture axes.
        internal TwoMassFolds(double stiffnessScale, int substeps, double sizeScale)
        {
            AhSettings.Range(stiffnessScale, 0.6, 2, nameof(stiffnessScale));
            if (substeps < 1 || substeps > 16) throw new ArgumentOutOfRangeException(nameof(substeps));
            stiffness = stiffnessScale;
            AhSettings.Range(sizeScale, 0.25, 1, nameof(sizeScale));
            scale = sizeScale;
            steps = substeps;
            dt = 1.0 / (AhSettings.SampleRate * steps * scale);
        }

        public double Next(double pressurePa) => Next(pressurePa, stiffness);

        internal double Next(double pressurePa, double stiffness)
        {
            AhSettings.Range(stiffness, 0.6, 2, nameof(stiffness));
            AhSettings.Range(pressurePa, 0, 2000, nameof(pressurePa));
            for (int i = 0; i < steps; i++)
            {
                double a = 0.00018 + x, b = 0.00014 + y;
                double ratio = a > 0 ? Math.Max(0, Math.Min(a, b)) / a : 0;
                double force = a > 0 ? pressurePa * Length * 0.0025 * (1 - ratio * ratio) : 0;
                double coupling = 25 * (x - y);
                // Negative half-gaps compress contact springs. No flow during contact.
                vx += dt * (force - 0.02 * vx - stiffness * (80 * x + coupling + 240 * Math.Min(0, a))) / 0.000125;
                vy += dt * (-0.02 * vy - stiffness * (8 * y - coupling + 24 * Math.Min(0, b))) / 0.000025;
                x += dt * vx;
                y += dt * vy;
            }
            return 0.7 * Area * Math.Sqrt(2 * pressurePa / PressureGlottis.AirDensity);
        }
    }

    public static class TwoMassVoice
    {
        // One two-second breath. The tract receives flow without feeding back to the folds.
        public static AhResult Render(double pressurePa, double stiffnessScale,
            Action<int, double, double, double, double>? observe = null)
        {
            AhSettings.Range(pressurePa, 0, 2000, nameof(pressurePa));
            var folds = new TwoMassFolds(stiffnessScale);
            var tract = new FixedTract(new AhSettings());
            const int rate = AhSettings.SampleRate;
            var dry = new float[rate * 2];
            var source = new float[dry.Length];
            double previousFlow = 0, previousLip = 0;
            for (int i = 0; i < dry.Length; i++)
            {
                double time = i / (double)rate;
                double ramp = Math.Max(0, Math.Min(1, Math.Min(time / 0.15, (1.85 - time) / 0.25)));
                double envelope = 0.5 - 0.5 * Math.Cos(Math.PI * ramp);
                double p = pressurePa * envelope * envelope;
                double flow = folds.Next(p);
                double lip = tract.TickFlow(flow);
                observe?.Invoke(i, p, folds.LowerGap, folds.UpperGap, flow);
                dry[i] = (float)(lip - previousLip);
                source[i] = (float)(flow - previousFlow);
                previousLip = lip;
                previousFlow = flow;
            }
            double dg = Normalize(dry, 0.16);
            double sg = Normalize(source, 0.16);
            return new AhResult(dry, source, dg, sg);
        }

        // Limit gain for subthreshold breaths so numerical residue stays quiet.
        internal static double Normalize(float[] data, double peak)
        {
            double max = 0;
            foreach (float x in data) max = Math.Max(max, Math.Abs(x));
            if (double.IsNaN(max) || double.IsInfinity(max)) throw new InvalidOperationException("Unstable two-mass output.");
            double gain = Math.Min(15000, peak / Math.Max(1e-12, max));
            for (int i = 0; i < data.Length; i++) data[i] = (float)(data[i] * gain);
            return gain;
        }
    }
}
