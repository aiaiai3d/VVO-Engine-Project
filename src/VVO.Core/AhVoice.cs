using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace VVO.Core
{
    [Serializable, DataContract]
    public sealed class AhSettings
    {
        [DataMember(Order = 0)] public string Model = "vvo-ah-tube-v1";
        [DataMember(Order = 1)] public double PitchHz = 160;
        [DataMember(Order = 2)] public double Seconds = 2;
        [DataMember(Order = 3)] public double OpenQuotient = 0.65;
        [DataMember(Order = 4)] public double Peak = 0.16;
        [DataMember(Order = 5)] public double GlottalReflection = 0.75;
        [DataMember(Order = 6)] public double LipReflection = -0.85;
        [DataMember(Order = 7)] public double PropagationGain = 0.998;
        // Synthetic /a/ candidate, glottis -> lips. Not measured anatomy.
        [DataMember(Order = 8)] public double[] AreasCm2 = {
            0.8, 0.8, 0.8, 0.8, 0.8, 0.8, 0.8, 0.8,
            0.8, 0.9, 1.1, 1.6, 2.5, 3.5, 4.5, 4.5,
            4.5, 4.5, 4.5, 4.5, 4.5, 4.5, 4.5, 4.5 };
        [DataMember(Order = 9, EmitDefaultValue = false)] public VoiceMotion? Motion;
        [DataMember(Order = 10, EmitDefaultValue = false)] public PressureSettings? Pressure;
        [DataMember(Order = 11, EmitDefaultValue = false)] public TractAcoustics? Acoustics;

        public const int SampleRate = 48000;
        public const double SoundSpeedMetresPerSecond = 343;
        public const double TractLengthCm = 24 * SoundSpeedMetresPerSecond / SampleRate * 100;

        public void Validate()
        {
            if (Model == "vvo-ah-tube-v1" && Motion == null && Pressure == null && Acoustics == null) { }
            else if (Model == "vvo-ah-tube-v2" && Motion != null && Pressure == null && Acoustics == null) Motion.Validate();
            else if (Model == "vvo-ah-tube-v3" && Motion == null && Pressure != null && Acoustics == null) Pressure.Validate();
            else if (Model == "vvo-ah-tube-v4" && Motion == null && Pressure != null && Acoustics != null)
            { Pressure.Validate(); Acoustics.Validate(); }
            else throw new ArgumentException("Unsupported voice model/settings combination.");
            Range(PitchHz, 80, 300, nameof(PitchHz));
            Range(Seconds, 0.1, 10, nameof(Seconds));
            Range(OpenQuotient, 0.4, 0.85, nameof(OpenQuotient));
            Range(Peak, 0, 0.25, nameof(Peak));
            Range(GlottalReflection, 0, 0.95, nameof(GlottalReflection));
            Range(LipReflection, -0.95, 0, nameof(LipReflection));
            Range(PropagationGain, 0.95, 0.9999, nameof(PropagationGain));
            if (AreasCm2 == null || AreasCm2.Length != 24)
                throw new ArgumentException("Exactly 24 tube areas are required.");
            foreach (double area in AreasCm2) Range(area, 0.1, 10, nameof(AreasCm2));
        }

        internal static void Range(double value, double min, double max, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < min || value > max)
                throw new ArgumentOutOfRangeException(name);
        }

        public string ToJson()
        {
            Validate();
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(AhSettings)).WriteObject(stream, this);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        public static AhSettings FromJson(string json)
        {
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var value = (AhSettings?)new DataContractJsonSerializer(typeof(AhSettings)).ReadObject(stream);
                if (value == null) throw new ArgumentException("Missing settings.");
                value.Validate();
                return value;
            }
        }
    }

    /// <summary>Prescribed, smooth asymmetric glottal-flow pulse; not vocal-fold mechanics.</summary>
    public sealed class GlottalSource
    {
        private readonly double increment, opening, closing;
        private double phase;
        public GlottalSource(double pitchHz, double openQuotient)
        {
            AhSettings.Range(pitchHz, 80, 300, nameof(pitchHz));
            AhSettings.Range(openQuotient, 0.4, 0.85, nameof(openQuotient));
            increment = pitchHz / AhSettings.SampleRate;
            opening = openQuotient * 0.7;
            closing = openQuotient - opening;
        }
        public double Next()
        {
            double flow = phase < opening ? 0.5 * (1 - Math.Cos(Math.PI * phase / opening)) :
                phase < opening + closing ? 0.5 * (1 + Math.Cos(Math.PI * (phase - opening) / closing)) : 0;
            phase += increment;
            phase -= Math.Floor(phase);
            return flow;
        }
    }

    /// <summary>24 one-sample cylindrical sections, pressure traveling waves, 17.15 cm at 48 kHz.</summary>
    public sealed class FixedTract
    {
        private double[] right = new double[24], left = new double[24];
        private double[] nextRight = new double[24], nextLeft = new double[24];
        private readonly double[] reflection = new double[23];
        private readonly double glottis, lips, loss, lipArea;
        private readonly double wallMix, lipMemory;
        private readonly double[] priorWallRight = new double[24], priorWallLeft = new double[24];
        private double lipState;
        public double InputImpedance { get; }
        public double IncomingPressure => left[0];
        public FixedTract(AhSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            settings.Validate();
            for (int i = 0; i < 23; i++)
                reflection[i] = (settings.AreasCm2[i] - settings.AreasCm2[i + 1]) /
                    (settings.AreasCm2[i] + settings.AreasCm2[i + 1]);
            glottis = settings.GlottalReflection;
            lips = settings.LipReflection;
            loss = settings.PropagationGain;
            lipArea = settings.AreasCm2[23];
            wallMix = settings.Acoustics?.WallMix ?? 0;
            lipMemory = settings.Acoustics?.LipMemory ?? 0;
            InputImpedance = PressureGlottis.AirDensity * AhSettings.SoundSpeedMetresPerSecond / (settings.AreasCm2[0] * 1e-4);
        }
        public double Tick(double excitation)
        {
            if (double.IsNaN(excitation) || double.IsInfinity(excitation))
                throw new ArgumentException("Excitation must be finite.");
            return Advance(excitation + glottis * left[0]);
        }

        // A prescribed SI volume velocity at the entrance implies p+ = p- + ZU.
        // Convert the outgoing lip pressure wave to m^3/s; legacy Tick uses relative units.
        public double TickFlow(double cubicMetresPerSecond)
        {
            if (double.IsNaN(cubicMetresPerSecond) || double.IsInfinity(cubicMetresPerSecond))
                throw new ArgumentException("Flow must be finite.");
            return Advance(left[0] + InputImpedance * cubicMetresPerSecond) * 1e-4 /
                (PressureGlottis.AirDensity * AhSettings.SoundSpeedMetresPerSecond);
        }

        private double Advance(double outgoingPressure)
        {
            // Relative lip volume flow; absolute air pressure/flow calibration is not implemented.
            // Reflected and transmitted volume flow share the same boundary state.
            // Zero memory retains the original arithmetic and exact legacy samples.
            double output = lipArea * (1 - lips) * right[23];
            nextRight[0] = outgoingPressure;
            nextLeft[23] = lips * right[23];
            if (lipMemory != 0)
            {
                lipState = (1 - lipMemory) * right[23] + lipMemory * lipState;
                nextLeft[23] = lips * lipState;
                output = lipArea * (right[23] - nextLeft[23]);
            }
            for (int i = 0; i < 23; i++)
            {
                double r = reflection[i];
                nextLeft[i] = r * right[i] + (1 - r) * left[i + 1];
                nextRight[i + 1] = (1 + r) * right[i] - r * left[i + 1];
            }
            for (int i = 0; i < 24; i++)
            {
                if (wallMix != 0)
                {
                    double r = nextRight[i], l = nextLeft[i];
                    nextRight[i] = (1 - wallMix) * r + wallMix * priorWallRight[i];
                    nextLeft[i] = (1 - wallMix) * l + wallMix * priorWallLeft[i];
                    priorWallRight[i] = r; priorWallLeft[i] = l;
                }
                nextRight[i] *= loss; nextLeft[i] *= loss;
            }
            var swap = right; right = nextRight; nextRight = swap;
            swap = left; left = nextLeft; nextLeft = swap;
            return output;
        }
    }

    public sealed class AhResult
    {
        public float[] Dry { get; }
        public float[] Source { get; }
        public double DryGain { get; }
        public double SourceGain { get; }
        internal AhResult(float[] dry, float[] source, double dryGain, double sourceGain)
        { Dry = dry; Source = source; DryGain = dryGain; SourceGain = sourceGain; }
    }

    public static class AhVoice
    {
        public static AhResult Render(AhSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            settings.Validate();
            var source = new GlottalSource(settings.PitchHz, settings.OpenQuotient);
            var movingSource = settings.Motion == null ? null : new MovingGlottalSource(settings);
            var tract = new FixedTract(settings);
            var pressureSource = settings.Pressure == null ? null : new PressureGlottis(settings);
            int count = (int)Math.Round(settings.Seconds * AhSettings.SampleRate);
            var dry = new float[count];
            var sourceOnly = new float[count];
            double previousLip = 0, previousFlow = 0;
            int fade = Math.Min(2400, count / 2); // 50 ms raised-cosine onset/offset.
            for (int i = 0; i < count; i++)
            {
                double flow = pressureSource != null ? pressureSource.Next(tract.IncomingPressure, tract.InputImpedance) :
                    movingSource == null ? source.Next() : movingSource.Next();
                double lip = pressureSource != null ? tract.TickFlow(flow) : tract.Tick(flow);
                // v1 keeps its original output fade. v2 shapes the excitation before the tube;
                // a short final taper removes any residual ringing at the clip boundary.
                int outputFade = movingSource == null && pressureSource == null ? fade : 240;
                double t = Math.Min(1.0, Math.Min(i, count - 1 - i) / (double)outputFade);
                double envelope = 0.5 - 0.5 * Math.Cos(Math.PI * t);
                // First-difference radiation approximation; no room or distance model yet.
                dry[i] = (float)((lip - previousLip) * envelope);
                sourceOnly[i] = (float)((flow - previousFlow) * envelope);
                previousLip = lip; previousFlow = flow;
            }
            double dryGain = Normalize(dry, settings.Peak);
            double sourceGain = Normalize(sourceOnly, settings.Peak);
            return new AhResult(dry, sourceOnly, dryGain, sourceGain);
        }

        private static double Normalize(float[] samples, double peak)
        {
            double maximum = 0;
            foreach (float value in samples)
            {
                if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidOperationException("Unstable voice output.");
                maximum = Math.Max(maximum, Math.Abs(value));
            }
            double gain = maximum == 0 ? 0 : peak / maximum;
            for (int i = 0; i < samples.Length; i++) samples[i] = (float)(samples[i] * gain);
            return gain;
        }

        public static void Export(string directory, string stem, AhSettings settings)
        {
            // Render/validate before writing. Existing files with this stem are regenerated.
            AhResult result = Render(settings);
            string json = settings.ToJson();
            Directory.CreateDirectory(directory);
            WaveFile.WriteMono16(Path.Combine(directory, stem + "-dry.wav"), result.Dry, AhSettings.SampleRate);
            WaveFile.WriteMono16(Path.Combine(directory, stem + "-source.wav"), result.Source, AhSettings.SampleRate);
            File.WriteAllText(Path.Combine(directory, stem + ".settings.json"), json);
        }
    }
}
