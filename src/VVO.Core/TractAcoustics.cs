using System;
using System.Runtime.Serialization;

namespace VVO.Core
{
    // Passive, deliberately simplified loss and open-end reflection experiments.
    // Values are not fitted to human anatomy; filters also alter phase/delay.
    [Serializable, DataContract]
    public sealed class TractAcoustics
    {
        [DataMember(Order = 0)] public double WallMix;
        [DataMember(Order = 1)] public double LipMemory;

        public void Validate()
        {
            AhSettings.Range(WallMix, 0, 0.2, nameof(WallMix));
            AhSettings.Range(LipMemory, 0, 0.85, nameof(LipMemory));
        }

        public static AhSettings Preset(int stage)
        {
            var s = PressureSettings.Preset(true);
            s.Model = "vvo-ah-tube-v4";
            s.Acoustics = new TractAcoustics();
            switch (stage)
            {
                case 0: s.PropagationGain = 0.994; break; // broadband damping only
                case 1: s.Acoustics.LipMemory = 0.65; break; // frequency-dependent lips only
                case 2: s.Acoustics.WallMix = 0.08; break; // frequency-dependent propagation only
                case 3: s.LipReflection = -0.55; break; // weaker broadband lip reflection only
                default: throw new ArgumentOutOfRangeException(nameof(stage));
            }
            return s;
        }
    }
}
