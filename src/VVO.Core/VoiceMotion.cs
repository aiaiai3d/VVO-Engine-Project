using System;
using System.Runtime.Serialization;

namespace VVO.Core
{
    // Experimental source controls, not measured physiology. All amplitudes are relative.
    [Serializable, DataContract]
    public sealed class VoiceMotion
    {
        [DataMember(Order = 0)] public double AttackSeconds = 0.14;
        [DataMember(Order = 1)] public double ReleaseSeconds = 0.22;
        [DataMember(Order = 2)] public double PitchDrift;
        [DataMember(Order = 3)] public double Jitter;
        [DataMember(Order = 4)] public double Shimmer;
        [DataMember(Order = 5)] public double OpenQuotientVariation;
        [DataMember(Order = 6)] public double Breath;
        [DataMember(Order = 7)] public uint Seed = 123456789;

        public void Validate()
        {
            AhSettings.Range(AttackSeconds, 0.01, 1, nameof(AttackSeconds));
            AhSettings.Range(ReleaseSeconds, 0.01, 1, nameof(ReleaseSeconds));
            AhSettings.Range(PitchDrift, 0, 0.06, nameof(PitchDrift));
            AhSettings.Range(Jitter, 0, 0.02, nameof(Jitter));
            AhSettings.Range(Shimmer, 0, 0.12, nameof(Shimmer));
            AhSettings.Range(OpenQuotientVariation, 0, 0.05, nameof(OpenQuotientVariation));
            AhSettings.Range(Breath, 0, 0.08, nameof(Breath));
            if (Seed == 0) throw new ArgumentOutOfRangeException(nameof(Seed));
        }

        // Cumulative comparisons: envelope only, variation, then breath.
        public static VoiceMotion Preset(int stage)
        {
            if (stage < 1 || stage > 3) throw new ArgumentOutOfRangeException(nameof(stage));
            var result = new VoiceMotion();
            if (stage >= 2)
            {
                result.PitchDrift = 0.018;
                result.Jitter = 0.004;
                result.Shimmer = 0.035;
                result.OpenQuotientVariation = 0.015;
            }
            if (stage == 3) result.Breath = 0.025;
            return result;
        }
    }

    // Prescribed time-varying glottal flow. A separate PRNG for aspiration keeps
    // the voiced component identical when only breath is changed.
    public sealed class MovingGlottalSource
    {
        private readonly double pitch, oq, attack, release, drift, jitter, shimmer, oqVariation, breath;
        private readonly int count;
        private uint cycleState, noiseState;
        private int sample;
        private double phase, cyclePitch, cycleAmplitude, cycleOq, noiseLow, noiseSmooth;

        public MovingGlottalSource(AhSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            settings.Validate();
            var motion = settings.Motion ?? throw new ArgumentException("Motion settings required.");
            pitch = settings.PitchHz; oq = settings.OpenQuotient;
            count = (int)Math.Round(settings.Seconds * AhSettings.SampleRate);
            double duration = (count - 1.0) / AhSettings.SampleRate;
            double scale = Math.Min(1, duration / (motion.AttackSeconds + motion.ReleaseSeconds));
            attack = motion.AttackSeconds * scale; release = motion.ReleaseSeconds * scale;
            drift = motion.PitchDrift; jitter = motion.Jitter; shimmer = motion.Shimmer;
            oqVariation = motion.OpenQuotientVariation; breath = motion.Breath;
            cycleState = motion.Seed; noiseState = motion.Seed ^ 0x9E3779B9u;
            if (noiseState == 0) noiseState = 1;
            NextCycle();
        }

        private static double RandomSigned(ref uint state)
        {
            state ^= state << 13; state ^= state >> 17; state ^= state << 5;
            return state * (2.0 / uint.MaxValue) - 1;
        }

        private void NextCycle()
        {
            cyclePitch = 1 + jitter * RandomSigned(ref cycleState);
            cycleAmplitude = 1 + shimmer * RandomSigned(ref cycleState);
            cycleOq = Math.Max(0.4, Math.Min(0.85, oq + oqVariation * RandomSigned(ref cycleState)));
        }

        public double Next()
        {
            if (sample >= count) return 0;
            double time = sample / (double)AhSettings.SampleRate;
            double remaining = (count - 1 - sample) / (double)AhSettings.SampleRate;
            double fade = Math.Max(0, Math.Min(1, Math.Min(time / attack, remaining / release)));
            double envelope = 0.5 - 0.5 * Math.Cos(Math.PI * fade);
            double opening = cycleOq * 0.7;
            double pulse = phase < opening ? 0.5 * (1 - Math.Cos(Math.PI * phase / opening)) :
                phase < cycleOq ? 0.5 * (1 + Math.Cos(Math.PI * (phase - opening) / (cycleOq - opening))) : 0;

            // Two smoothing poles limit the HF content before lip differentiation.
            // This is relative colored noise gated by the open phase, not turbulence CFD.
            noiseLow += 0.14 * (RandomSigned(ref noiseState) - noiseLow);
            noiseSmooth += 0.14 * (noiseLow - noiseSmooth);
            double flow = envelope * pulse * (cycleAmplitude + breath * noiseSmooth);
            double slowPitch = 1 + drift * Math.Sin(2 * Math.PI * 0.65 * time);
            phase += pitch * cyclePitch * slowPitch / AhSettings.SampleRate;
            if (phase >= 1) { phase -= Math.Floor(phase); NextCycle(); }
            sample++;
            return flow;
        }
    }
}
