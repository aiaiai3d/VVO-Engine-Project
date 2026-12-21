using System.Text.Json;
using VVO.Core;

internal static class BreathExperiment
{
    public static void Export(string directory)
    {
        const int rate = AhSettings.SampleRate;
        var mix = new List<float>();
        void Add(float[] data)
        {
            if (mix.Count > 0) mix.AddRange(new float[rate / 2]);
            mix.AddRange(data.Take(2 * rate));
            if (data.Length < 2 * rate) mix.AddRange(new float[2 * rate - data.Length]);
        }
        Add(FirstCry.RenderMouth(1.45, MouthMode.Moving).Dry);
        var reports = new List<object>();
        foreach (bool vary in new[] { false, true })
        {
            string name = vary ? "tension" : "release";
            string path = Path.Combine(directory, "breath-v8-" + name);
            using var trace = new StreamWriter(path + ".csv");
            trace.WriteLine("sample,pressure_pa,available_ml,flow_ml_s,stiffness");
            double outMl = 0, peakPa = 0;
            var voice = FirstCry.RenderBreaths(vary, observe: s =>
            {
                if (s.Index < CryBreathing.Exhale)
                {
                    outMl += s.FlowMlPerSec / rate;
                    peakPa = Math.Max(peakPa, s.PressurePa);
                }
                if (s.Index % 4 == 0)
                    trace.WriteLine(FormattableString.Invariant($"{s.Index},{s.PressurePa:G9},{s.AvailableMl:G9},{s.FlowMlPerSec:G9},{s.Stiffness:G9}"));
            });
            WaveFile.WriteMono16(path + ".wav", voice.Dry, rate);
            Add(voice.Dry.Take(CryBreathing.Cycle).ToArray());
            var rms = voice.Dry.Take(CryBreathing.Exhale).Chunk(rate / 20)
                .Select(block => Math.Sqrt(block.Average(x => (double)x * x))).ToArray();
            reports.Add(new { name, firstExpiredMl = outMl, firstPeakPa = peakPa, firstRms50ms = rms, voice.DryGain });
        }
        WaveFile.WriteMono16(Path.Combine(directory, "breath-comparison.wav"), mix.ToArray(), rate);
        File.WriteAllText(Path.Combine(directory, "breath-comparison.json"), JsonSerializer.Serialize(new {
            order = new[] { "V7 moving", "release", "tension" }, clipSeconds = 2, gapSeconds = 0.5,
            weightKg = 3.2, CryBreathing.MlPerKg, CryBreathing.Exhale, CryBreathing.Inhale, sampleRate = rate,
            traceStride = 4, reports
        }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
