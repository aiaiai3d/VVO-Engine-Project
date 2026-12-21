using System;
using System.Runtime.Serialization;

namespace VVO.Core
{
    [Serializable, DataContract]
    public sealed class PressureSettings
    {
        [DataMember(Order = 0)] public double SubglottalPa = 800;
        [DataMember(Order = 1)] public double MaxAreaCm2 = 0.12;
        [DataMember(Order = 2)] public double DischargeCoefficient = 0.7;
        [DataMember(Order = 3)] public double AttackSeconds = 0.14;
        [DataMember(Order = 4)] public double ReleaseSeconds = 0.22;
        [DataMember(Order = 5)] public bool CoupleReturningPressure = true;

        public void Validate()
        {
            AhSettings.Range(SubglottalPa, 0, 2000, nameof(SubglottalPa));
            AhSettings.Range(MaxAreaCm2, 0, 0.3, nameof(MaxAreaCm2));
            AhSettings.Range(DischargeCoefficient, 0.3, 1, nameof(DischargeCoefficient));
            AhSettings.Range(AttackSeconds, 0.01, 1, nameof(AttackSeconds));
            AhSettings.Range(ReleaseSeconds, 0.01, 1, nameof(ReleaseSeconds));
        }

        public static AhSettings Preset(bool coupled = true) => new AhSettings
        {
            Model = "vvo-ah-tube-v3", Pressure = new PressureSettings { CoupleReturningPressure = coupled }
        };
    }

    // Prescribed opening area plus a quasi-steady pressure-flow boundary.
    // SI units. The pressure reservoir and opening are controlled, not simulated tissue/lungs.
    public sealed class PressureGlottis
    {
        public const double AirDensity = 1.2;
        private readonly GlottalSource opening;
        private readonly double peakPressure, maxArea, coefficient, attack, release;
        private readonly bool coupled;
        private readonly int count;
        private int sample;

        public PressureGlottis(AhSettings settings)
        {
            settings.Validate();
            var p = settings.Pressure ?? throw new ArgumentException("Pressure settings required.");
            opening = new GlottalSource(settings.PitchHz, settings.OpenQuotient);
            peakPressure = p.SubglottalPa; maxArea = p.MaxAreaCm2 * 1e-4;
            coefficient = p.DischargeCoefficient; coupled = p.CoupleReturningPressure;
            count = (int)Math.Round(settings.Seconds * AhSettings.SampleRate);
            double duration = (count - 1.0) / AhSettings.SampleRate;
            double scale = Math.Min(1, duration / (p.AttackSeconds + p.ReleaseSeconds));
            attack = p.AttackSeconds * scale; release = p.ReleaseSeconds * scale;
        }

        // D = Ps - 2 p-, D = Z U + rho U|U|/(2 (Cd A)^2).
        // Stable quadratic root. Signed flow also permits a brief reversed pressure gradient.
        // Closed aperture produces exactly zero flow, regardless of pressure.
        public static double SolveFlow(double drivePa, double impedance, double areaM2, double discharge)
        {
            AhSettings.Range(drivePa, -1e9, 1e9, nameof(drivePa));
            AhSettings.Range(impedance, 0, 1e9, nameof(impedance));
            AhSettings.Range(areaM2, 0, 0.001, nameof(areaM2));
            AhSettings.Range(discharge, 0.3, 1, nameof(discharge));
            if (areaM2 == 0 || drivePa == 0) return 0;
            double w = discharge * areaM2 * Math.Sqrt(2 / AirDensity);
            double d = Math.Abs(drivePa), zw = impedance * w;
            return Math.Sign(drivePa) * (2 * d * w / (zw + Math.Sqrt(zw * zw + 4 * d)));
        }

        public double Next(double incomingPressure, double impedance)
        {
            if (sample >= count) return 0;
            double time = sample / (double)AhSettings.SampleRate;
            double remaining = (count - 1 - sample) / (double)AhSettings.SampleRate;
            double fade = Math.Max(0, Math.Min(1, Math.Min(time / attack, remaining / release)));
            double envelope = 0.5 - 0.5 * Math.Cos(Math.PI * fade);
            // Squared ramp: unloaded flow scales with sqrt(pressure), so approaches v2's envelope.
            double upstream = peakPressure * envelope * envelope;
            double area = maxArea * opening.Next();
            sample++;
            // Uncoupled comparison uses the same local impedance, but ignores returning waves.
            return SolveFlow(upstream - (coupled ? 2 * incomingPressure : 0), impedance, area, coefficient);
        }
    }
}
