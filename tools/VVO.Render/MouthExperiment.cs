using System.Text.Json;
using VVO.Core;

internal static class MouthExperiment
{
    public static void Export(string directory)
    {
        const int rate = AhSettings.SampleRate;
        const double effort = 1.45;
        var clips = new List<(string name, float[] audio, double rms, double peak)>();
        var reference = FirstCry.Render(effort);
        void Add(string name, AhResult voice)
        {
            if (!reference.Source.SequenceEqual(voice.Source)) throw new InvalidOperationException("Source changed");
            var data = voice.Dry;
            clips.Add((name, data, Math.Sqrt(data.Average(x => (double)x * x)), data.Max(Math.Abs)));
            WaveFile.WriteMono16(Path.Combine(directory, "mouth-v7-" + name + ".wav"), data, rate);
        }
        Add("reference", reference);
        Add("rest", FirstCry.RenderMouth(effort, MouthMode.Rest));
        Add("open", FirstCry.RenderMouth(effort, MouthMode.Open));
        using var trace = new StreamWriter(Path.Combine(directory, "mouth-motion.csv"));
        trace.WriteLine("sample,pressure_pa,jaw_fraction,tongue_fraction,lip_cm2");
        Add("moving", FirstCry.RenderMouth(effort, MouthMode.Moving, (i,p,j,t,a) =>
        {
            if (i % 48 == 0) trace.WriteLine(FormattableString.Invariant($"{i},{p:G9},{j:G9},{t:G9},{a:G9}"));
        }));
        Add("wall", FirstCry.RenderMouth(effort, MouthMode.MovingWithWall));
        double target = clips.Min(c => 0.13 * c.rms / c.peak);
        var mix = new List<float>();
        foreach (var c in clips)
        {
            if (mix.Count > 0) mix.AddRange(new float[rate / 2]);
            mix.AddRange(c.audio.Select(x => (float)(x * target / c.rms)));
        }
        WaveFile.WriteMono16(Path.Combine(directory, "mouth-comparison.wav"), mix.ToArray(), rate);
        File.WriteAllText(Path.Combine(directory, "mouth-comparison.json"), JsonSerializer.Serialize(new {
            sampleRate = rate, effort, clipSeconds = 2, gapSeconds = 0.5, comparisonRms = target,
            clips = clips.Select(c => new { c.name, c.rms, c.peak, comparisonGain = target / c.rms })
        }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
