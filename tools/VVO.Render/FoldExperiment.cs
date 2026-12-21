using System.Text.Json;
using VVO.Core;

internal static class FoldExperiment
{
    public static void Export(string directory)
    {
        const int rate = AhSettings.SampleRate;
        var comparison = new List<float>();
        var reports = new List<object>();
        foreach (var (name, pressure, stiffness) in new[] {
            ("soft-drive", 500, 1.0), ("baseline", 800, 1.0), ("stiffer", 800, 1.4), ("low-drive", 100, 1.0) })
        {
            string stem = "fold-v5-" + name;
            string path = Path.Combine(directory, stem);
            var crossings = new List<int>();
            double last = 0, peak = 0, minimum = double.MaxValue;
            using var trace = new StreamWriter(path + ".trace.csv");
            trace.WriteLine("sample,pressure_pa,lower_half_gap_mm,upper_half_gap_mm,flow_ml_s");
            var result = TwoMassVoice.Render(pressure, stiffness, (i, p, a, b, flow) =>
            {
                if (i >= rate / 2 && i < 3 * rate / 2)
                {
                    peak = Math.Max(peak, flow);
                    minimum = Math.Min(minimum, flow);
                    if (last <= 0 && flow > 0) crossings.Add(i);
                }
                if (i % 8 == 0)
                    trace.WriteLine(FormattableString.Invariant($"{i},{p:G9},{a*1000:G9},{b*1000:G9},{flow*1e6:G9}"));
                last = flow;
            });
            double? hz = crossings.Count < 3 ? null : (crossings.Count - 1.0) * rate / (crossings[^1] - crossings[0]);
            reports.Add(new { stem, pressurePa = pressure, stiffnessScale = stiffness, reopeningHz = hz,
                peakToPeakFlowMlPerSecond = (peak - minimum) * 1e6, result.DryGain, result.SourceGain });
            Console.WriteLine($"V5 {name}: reopening {hz:F2} Hz, flow p-p {(peak-minimum)*1e6:F3} mL/s");
            WaveFile.WriteMono16(path + "-dry.wav", result.Dry, rate);
            WaveFile.WriteMono16(path + "-source.wav", result.Source, rate);
            if (name == "low-drive") continue;
            if (comparison.Count > 0) comparison.AddRange(new float[rate / 2]);
            comparison.AddRange(result.Dry);
        }
        WaveFile.WriteMono16(Path.Combine(directory, "fold-comparison.wav"), comparison.ToArray(), rate);
        File.WriteAllText(Path.Combine(directory, "fold-comparison.json"), JsonSerializer.Serialize(new {
            clipSeconds = 2, gapSeconds = 0.5, order = new[] { "soft-drive", "baseline", "stiffer" },
            windowSeconds = new[] { 0.5, 1.5 }, traceStride = 8, sampleRate = rate, reports
        }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
