using System.Text.Json;
using VVO.Core;

internal static class CryExperiment
{
    public static void Export(string directory)
    {
        const int rate = AhSettings.SampleRate;
        var comparison = new List<float>();
        var reports = new List<object>();
        foreach (var (name, shortTract, effort) in new[] {
            ("long", false, 1.0), ("short", true, 1.0), ("strong", true, 1.45) })
        {
            string path = Path.Combine(directory, "cry-v6-" + name);
            var openings = new List<int>();
            double last = 0, peak = 0, used = 0;
            using var trace = new StreamWriter(path + ".trace.csv");
            trace.WriteLine("sample,pressure_pa,reserve_ml,flow_ml_s");
            var audio = FirstCry.Render(effort, shortTract, (i, pressure, reserve, flow) =>
            {
                if (last == 0 && flow > 0 && i > 0) openings.Add(i);
                last = flow;
                peak = Math.Max(pressure, peak);
                used += flow / rate;
                if (i % 4 == 0)
                    trace.WriteLine(FormattableString.Invariant($"{i},{pressure:G9},{reserve:G9},{flow:G9}"));
            });
            double? Rate(int[] events) => events.Length < 3 ? null :
                (events.Length - 1.0) * rate / (events[^1] - events[0]);
            var report = new { name, effort, sections = shortTract ? 11 : 24, peakPa = peak, usedMl = used,
                openings = openings.Count, earlyHz = Rate(openings.Take(50).ToArray()),
                lateHz = Rate(openings.TakeLast(50).ToArray()), audio.DryGain, audio.SourceGain };
            Console.WriteLine("V6 " + JsonSerializer.Serialize(report));
            reports.Add(report);
            WaveFile.WriteMono16(path + "-dry.wav", audio.Dry, rate);
            WaveFile.WriteMono16(path + "-source.wav", audio.Source, rate);
            if (comparison.Count > 0) comparison.AddRange(new float[rate / 2]);
            comparison.AddRange(audio.Dry);
        }
        WaveFile.WriteMono16(Path.Combine(directory, "cry-comparison.wav"), comparison.ToArray(), rate);
        File.WriteAllText(Path.Combine(directory, "cry-comparison.json"), JsonSerializer.Serialize(new {
            clipSeconds = 2, gapSeconds = 0.5, sampleRate = rate, traceStride = 4,
            FirstCry.ReserveMl, FirstCry.FoldScale, reports
        }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
