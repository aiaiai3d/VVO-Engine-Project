using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using VVO.Core;

if (args.Length < 1 || args.Length > 2)
{
    Console.Error.WriteLine("Usage: VVO.Render <output-directory> [ah-settings.json]");
    return 2;
}
string directory = Path.GetFullPath(args[0]);
Directory.CreateDirectory(directory);
string path = Path.Combine(directory, "diagnostic-220hz.wav");
float[] samples = DiagnosticTone.Generate();
WaveFile.WriteMono16(path, samples, 48000);
var report = new
{
    kind = "diagnostic-tone-not-a-voice", sampleRate = 48000, channels = 1,
    bitsPerSample = 16, durationSeconds = 2, frequencyHz = 220, amplitude = 0.1,
    peak = samples.Max(v => Math.Abs(v)),
    rms = Math.Sqrt(samples.Average(v => (double)v * v)),
    sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),
    coreVersion = typeof(DiagnosticTone).Assembly.GetName().Version?.ToString()
};
File.WriteAllText(Path.ChangeExtension(path, ".json"), JsonSerializer.Serialize(report,
    new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(path);
Console.WriteLine(JsonSerializer.Serialize(report));

// Follow-up listening presets. Keep the v2 envelope, seed and breath fixed;
// isolate the slow pitch motion, short-term variation, tube loss and tube shape.
AhSettings FeedbackPreset(int stage)
{
    var s = new AhSettings { Model = "vvo-ah-tube-v2", Motion = VoiceMotion.Preset(3) };
    s.Motion.PitchDrift = 0;
    if (stage >= 2)
    {
        s.Motion.Jitter *= 0.25;
        s.Motion.Shimmer *= 0.25;
        s.Motion.OpenQuotientVariation *= 0.25;
    }
    if (stage == 3) s.PropagationGain = 0.99;
    if (stage == 4)
    {
        for (int i = 0; i < 12; i++)
            s.AreasCm2[i] *= i < 8 ? 1.5 : 1.5 - (i - 8) * 0.125;
    }
    return s;
}
var settingsList = args.Length == 2
    ? new[] { ("ah-custom", AhSettings.FromJson(File.ReadAllText(args[1]))) }
    : new[] {
        ("ah-120", new AhSettings { PitchHz = 120 }), ("ah-160", new AhSettings()),
        ("ah-200", new AhSettings { PitchHz = 200 }),
        ("ah-v2-envelope", new AhSettings { Model = "vvo-ah-tube-v2", Motion = VoiceMotion.Preset(1) }),
        ("ah-v2-variation", new AhSettings { Model = "vvo-ah-tube-v2", Motion = VoiceMotion.Preset(2) }),
        ("ah-v2-breath", new AhSettings { Model = "vvo-ah-tube-v2", Motion = VoiceMotion.Preset(3) }),
        ("ah-v2-no-drift", FeedbackPreset(1)),
        ("ah-v2-steady", FeedbackPreset(2)),
        ("ah-v2-damped", FeedbackPreset(3)),
        ("ah-v2-wide-back", FeedbackPreset(4)),
        ("ah-v3-pressure-open", PressureSettings.Preset(false)),
        ("ah-v3-pressure-coupled", PressureSettings.Preset(true)),
        ("ah-v4-damped", TractAcoustics.Preset(0)),
        ("ah-v4-lips", TractAcoustics.Preset(1)),
        ("ah-v4-wall", TractAcoustics.Preset(2)),
        ("ah-v4-lip-leak", TractAcoustics.Preset(3))
    };
var comparisonStems = new[] { "ah-v2-breath", "ah-v2-no-drift", "ah-v2-steady", "ah-v2-damped", "ah-v2-wide-back" };
var comparison = new List<float>();
var pressureOrder = new[] { "ah-v2-envelope", "ah-v3-pressure-open", "ah-v3-pressure-coupled" };
var pressureComparison = new List<float>();
var acousticsOrder = new[] { "ah-v3-pressure-open", "ah-v3-pressure-coupled", "ah-v4-damped", "ah-v4-lips", "ah-v4-wall", "ah-v4-lip-leak" };
var acousticsComparison = new List<float>();
object? TracePressure(string stem, AhSettings settings, AhResult voice)
{
    if (settings.Pressure == null) return null;
    var tube = new FixedTract(settings);
    var glottis = new PressureGlottis(settings);
    var opening = new GlottalSource(settings.PitchHz, settings.OpenQuotient);
    int count = voice.Dry.Length, start = count / 4, end = 3 * count / 4;
    int traceEnd = Math.Min(end, start + (int)Math.Round(3 * AhSettings.SampleRate / settings.PitchHz));
    double flowPeak = 0, returnPeak = 0, returnSquared = 0, flowSquared = 0;
    var csv = new StringBuilder("sample,time_s,opening_cm2,flow_ml_s,return_pa,dry,source\n");
    for (int i = 0; i < count; i++)
    {
        double incoming = tube.IncomingPressure;
        double rawFlow = glottis.Next(incoming, tube.InputImpedance);
        double flow = rawFlow * 1e6;
        double area = opening.Next() * settings.Pressure.MaxAreaCm2;
        tube.TickFlow(rawFlow);
        if (i >= start && i < end)
        {
            flowPeak = Math.Max(flowPeak, Math.Abs(flow));
            returnPeak = Math.Max(returnPeak, Math.Abs(incoming));
            returnSquared += incoming * incoming; flowSquared += flow * flow;
        }
        if (i >= start && i < traceEnd)
            csv.AppendLine(FormattableString.Invariant($"{i},{i / (double)AhSettings.SampleRate:R},{area:R},{flow:R},{incoming:R},{voice.Dry[i]:R},{voice.Source[i]:R}"));
    }
    File.WriteAllText(Path.Combine(directory, stem + ".trace.csv"), csv.ToString());
    // Harmonic projections over the middle half, Hann-weighted (not formant estimates).
    double[] HarmonicBands(float[] signal)
    {
        var bands = new double[3];
        for (int h = 1; h * settings.PitchHz < 4000; h++)
        {
            double hz = h * settings.PitchHz, real = 0, imaginary = 0;
            for (int i = start; i < end; i++)
            {
                double x = signal[i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * (i - start) / (end - start - 1)));
                double angle = 2 * Math.PI * hz * (i - start) / AhSettings.SampleRate;
                real += x * Math.Cos(angle); imaginary += x * Math.Sin(angle);
            }
            bands[hz < 500 ? 0 : hz < 1500 ? 1 : 2] += real * real + imaginary * imaginary;
        }
        double sum = bands.Sum();
        return sum > 0 ? bands.Select(v => v / sum).ToArray() : bands;
    }
    return new { traceFile = stem + ".trace.csv", window = "middle half; CSV first three nominal periods of that window",
        flowPeakMlPerSecond = flowPeak, flowRmsMlPerSecond = Math.Sqrt(flowSquared / (end - start)),
        returnPeakPa = returnPeak, returnRmsPa = Math.Sqrt(returnSquared / (end - start)),
        harmonicBandHz = new[] { "<500", "500-<1500", "1500-<4000" },
        dryHarmonicFractions = HarmonicBands(voice.Dry), sourceHarmonicFractions = HarmonicBands(voice.Source) };
}
foreach (var (stem, settings) in settingsList)
{
    AhVoice.Export(directory, stem, settings);
    AhResult voice = AhVoice.Render(settings);
    var metadata = new
    {
        kind = "synthetic-a-candidate-not-validated-japanese-voice", model = settings.Model,
        sampleRate = AhSettings.SampleRate, channels = 1, bitsPerSample = 16,
        tractLengthCm = AhSettings.TractLengthCm, soundSpeed = AhSettings.SoundSpeedMetresPerSecond,
        settingsFile = stem + ".settings.json", room = "none-dry-mouth-output",
        radiation = settings.Pressure == null ? "first-difference-of-relative-lip-volume-flow" : "first-difference-of-lip-volume-flow-m3-per-s-before-normalization",
        sourceMeaning = settings.Pressure == null ? "radiated prescribed source" : "radiated glottal flow including returning pressure if enabled",
        normalization = "source-and-dry-independently-peak-normalized-not-loudness-matched",
        pressureDiagnostics = TracePressure(stem, settings, voice),
        dryGain = voice.DryGain, sourceGain = voice.SourceGain,
        peak = voice.Dry.Max(v => Math.Abs(v)),
        rms = Math.Sqrt(voice.Dry.Average(v => (double)v * v)),
        drySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(directory, stem + "-dry.wav")))),
        sourceSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(directory, stem + "-source.wav"))))
    };
    File.WriteAllText(Path.Combine(directory, stem + ".report.json"),
        JsonSerializer.Serialize(metadata, new JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine($"AH_RENDER_OK: {stem}; peak={metadata.peak:F4}; rms={metadata.rms:F5}");
    if (args.Length == 1 && comparisonStems.Contains(stem))
    {
        if (comparison.Count > 0) comparison.AddRange(new float[AhSettings.SampleRate / 2]);
        comparison.AddRange(voice.Dry);
    }
    if (args.Length == 1 && pressureOrder.Contains(stem))
    {
        if (pressureComparison.Count > 0) pressureComparison.AddRange(new float[AhSettings.SampleRate / 2]);
        pressureComparison.AddRange(voice.Dry);
    }
    if (args.Length == 1 && acousticsOrder.Contains(stem))
    {
        if (acousticsComparison.Count > 0) acousticsComparison.AddRange(new float[AhSettings.SampleRate / 2]);
        acousticsComparison.AddRange(voice.Dry);
    }
}
if (comparison.Count > 0)
{
    WaveFile.WriteMono16(Path.Combine(directory, "ah-feedback-comparison.wav"), comparison.ToArray(), AhSettings.SampleRate);
    File.WriteAllText(Path.Combine(directory, "ah-feedback-comparison.json"), JsonSerializer.Serialize(new
    {
        order = comparisonStems, clipSeconds = 2, gapSeconds = 0.5,
        normalization = "individual peak normalization, not loudness matched"
    }, new JsonSerializerOptions { WriteIndented = true }));
}
if (pressureComparison.Count > 0)
{
    WaveFile.WriteMono16(Path.Combine(directory, "ah-pressure-comparison.wav"), pressureComparison.ToArray(), AhSettings.SampleRate);
    File.WriteAllText(Path.Combine(directory, "ah-pressure-comparison.json"), JsonSerializer.Serialize(new
    {
        order = pressureOrder, clipSeconds = 2, gapSeconds = 0.5,
        normalization = "individual peak normalization, not loudness matched"
    }, new JsonSerializerOptions { WriteIndented = true }));
}
if (acousticsComparison.Count > 0)
{
    WaveFile.WriteMono16(Path.Combine(directory, "ah-acoustics-comparison.wav"), acousticsComparison.ToArray(), AhSettings.SampleRate);
    File.WriteAllText(Path.Combine(directory, "ah-acoustics-comparison.json"), JsonSerializer.Serialize(new
    { order = acousticsOrder, clipSeconds = 2, gapSeconds = 0.5, normalization = "individual peak normalization, not loudness matched" },
        new JsonSerializerOptions { WriteIndented = true }));
}
if (args.Length == 1)
{
    FoldExperiment.Export(directory);
    CryExperiment.Export(directory);
    MouthExperiment.Export(directory);
    BreathExperiment.Export(directory);
}
return 0;
