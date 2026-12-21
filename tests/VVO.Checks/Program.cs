using System.Text;
using VVO.Core;

void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}
void Reject(Action action, string message)
{
    try { action(); } catch (ArgumentException) { Console.WriteLine("PASS " + message); return; }
    throw new Exception(message);
}
float[] samples = DiagnosticTone.Generate();
Check(samples.Length == 96000, "2 seconds at 48 kHz");
Check(samples.All(float.IsFinite) && samples.Max(v => Math.Abs(v)) <= 0.100001,
    "finite samples and conservative peak");
Check(samples[0] == 0 && samples[^1] == 0, "faded boundaries");
Check(samples.SequenceEqual(DiagnosticTone.Generate()), "deterministic samples");
int crossings = Enumerable.Range(1, samples.Length - 1).Count(i => samples[i - 1] <= 0 && samples[i] > 0);
Check(Math.Abs(crossings / 2.0 - 220) <= 0.5, "220 Hz from zero crossings");
Reject(() => DiagnosticTone.Generate(seconds: double.NaN), "reject NaN duration");
Reject(() => DiagnosticTone.Generate(frequency: 24000), "reject Nyquist frequency");
string path = Path.Combine(Path.GetTempPath(), "vvo-check-" + Guid.NewGuid() + ".wav");
try
{
    WaveFile.WriteMono16(path, samples, 48000);
    byte[] bytes = File.ReadAllBytes(path);
    Check(bytes.Length == 192044 && BitConverter.ToInt32(bytes, 4) == bytes.Length - 8,
        "RIFF and file lengths");
    Check(Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF" && Encoding.ASCII.GetString(bytes, 8, 8) == "WAVEfmt ",
        "WAVE signature");
    Check(BitConverter.ToInt16(bytes, 20) == 1 && BitConverter.ToInt16(bytes, 22) == 1 &&
        BitConverter.ToInt32(bytes, 24) == 48000 && BitConverter.ToInt16(bytes, 34) == 16,
        "mono PCM16 format");
    double error = Enumerable.Range(0, samples.Length)
        .Max(i => Math.Abs(samples[i] - BitConverter.ToInt16(bytes, 44 + i * 2) / 32767.0));
    Check(error <= 0.5 / 32767 + 1e-8, "PCM round-trip within half a quantization step");
    Reject(() => WaveFile.WriteMono16(path, new[] { float.NaN }, 48000), "reject non-finite PCM");
    Check(bytes.SequenceEqual(File.ReadAllBytes(path)), "invalid input preserves existing output");
}
finally { if (File.Exists(path)) File.Delete(path); }
Console.WriteLine("All audio infrastructure checks passed.");

var settings = new AhSettings();
AhResult ah = AhVoice.Render(settings);
Check(ah.Dry.Length == 96000 && ah.Source.Length == 96000, "voice duration and source alignment");
Check(ah.Dry.All(float.IsFinite) && ah.Dry.Max(v => Math.Abs(v)) <= 0.160001f &&
    ah.Dry.Any(v => Math.Abs(v) > 0.01), "voice finite, non-silent and peak bounded");
Check(ah.Dry[0] == 0 && ah.Dry[^1] == 0, "voice click-free endpoints");
Check(ah.Dry.SequenceEqual(AhVoice.Render(AhSettings.FromJson(settings.ToJson())).Dry),
    "saved settings reproduce identical samples");
Check(!ah.Dry.SequenceEqual(ah.Source), "tract changes source signal");
var silent = AhVoice.Render(new AhSettings { Peak = 0 });
Check(silent.Dry.All(v => v == 0) && silent.Source.All(v => v == 0), "zero peak produces silence");
Reject(() => AhVoice.Render(new AhSettings { PitchHz = double.NaN }), "reject non-finite pitch");
Reject(() => AhVoice.Render(new AhSettings { Seconds = 100 }), "reject excessive allocation");
Reject(() => AhVoice.Render(new AhSettings { AreasCm2 = new double[24] }), "reject zero tube area");
Reject(() => AhVoice.Render(new AhSettings { LipReflection = -1.1 }), "reject active boundary");
Reject(() => AhVoice.Render(new AhSettings { AreasCm2 = new double[23] }), "reject wrong tube count");
var pulse = new GlottalSource(160, 0.65);
double[] cycle = Enumerable.Range(0, 600).Select(_ => pulse.Next()).ToArray();
Check(cycle.Take(300).Select((x, i) => Math.Abs(x - cycle[i + 300])).Max() < 1e-10,
    "glottal source period agrees with 160 Hz");
Check(cycle.All(x => x >= 0 && x <= 1) && cycle.Count(x => x == 0) > 100,
    "glottal pulse has bounded flow and closed interval");
var uniform = new AhSettings { AreasCm2 = Enumerable.Repeat(1.0, 24).ToArray() };
var tube = new FixedTract(uniform);
double[] impulse = Enumerable.Range(0, 8192).Select(i => tube.Tick(i == 0 ? 1 : 0)).ToArray();
Check(impulse.Take(24).All(x => x == 0) && impulse[24] > 0,
    "tube one-way propagation is exactly 24 samples");
double firstArrival = (1 - uniform.LipReflection) * Math.Pow(uniform.PropagationGain, 24);
Check(Math.Abs(impulse[24] - firstArrival) < 1e-12 &&
    Math.Abs(impulse[72] / impulse[24] - uniform.GlottalReflection * uniform.LipReflection *
        Math.Pow(uniform.PropagationGain, 48)) < 1e-12, "uniform tube analytic echo amplitude and sign");
double Magnitude(double[] signal, double hz)
{
    double real = 0, imaginary = 0;
    for (int i = 0; i < signal.Length; i++)
    { double angle = 2 * Math.PI * hz * i / 48000; real += signal[i] * Math.Cos(angle); imaginary -= signal[i] * Math.Sin(angle); }
    return Math.Sqrt(real * real + imaginary * imaginary);
}
Check(Magnitude(impulse, 500) > 3 * Magnitude(impulse, 1000),
    "uniform closed-open tube has quarter-wave resonance near 500 Hz");
Check(impulse.Skip(7000).Max(Math.Abs) < 1e-12, "passive tube impulse decays");
var candidateTube = new FixedTract(settings);
double[] candidateImpulse = Enumerable.Range(0, 8192).Select(i => candidateTube.Tick(i == 0 ? 1 : 0)).ToArray();
double PeakBetween(int lower, int upper) => Enumerable.Range(lower / 5, (upper - lower) / 5 + 1)
    .Select(i => i * 5.0).OrderByDescending(hz => Magnitude(candidateImpulse, hz)).First();
double f1 = PeakBetween(400, 950), f2 = PeakBetween(1000, 1800);
Check(f1 > 500 && f1 < 900 && f2 > 1000 && f2 < 1600, "candidate has separated low resonances in broad a-like bands");
Console.WriteLine($"Candidate tube resonances (5 Hz grid): {f1:F0}, {f2:F0} Hz; not a perceptual validation.");
foreach (double pitch in new[] { 80.0, 120, 200, 300 })
{
    var edge = new AhSettings { PitchHz = pitch, OpenQuotient = pitch == 80 ? 0.4 : 0.85,
        AreasCm2 = Enumerable.Range(0, 24).Select(i => i % 2 == 0 ? 0.1 : 10.0).ToArray() };
    Check(AhVoice.Render(edge).Dry.All(v => float.IsFinite(v) && Math.Abs(v) <= 0.160001),
        $"extreme area and pitch stress remains bounded ({pitch} Hz)");
}
Console.WriteLine("All voice prototype checks passed.");

AhSettings Moving(int stage) => new AhSettings { Model = "vvo-ah-tube-v2", Motion = VoiceMotion.Preset(stage) };
var envelopeSettings = Moving(1);
var variedSettings = Moving(2);
var breathSettings = Moving(3);
var envelopeVoice = AhVoice.Render(envelopeSettings);
var variedVoice = AhVoice.Render(variedSettings);
var breathVoice = AhVoice.Render(breathSettings);
Check(new[] { envelopeVoice, variedVoice, breathVoice }.All(r =>
    new[] { r.Dry, r.Source }.All(s => s.Length == 96000 && s[0] == 0 && s[^1] == 0 &&
        s.All(float.IsFinite) && s.Max(v => Math.Abs(v)) is > 0.1599f and <= 0.160001f)),
    "all v2 comparisons are finite, non-silent, aligned and faded");
Check(new[] { envelopeSettings, variedSettings, breathSettings }.All(s => s.AreasCm2.SequenceEqual(settings.AreasCm2)),
    "v2 comparisons retain v1 tract geometry");
Check(!envelopeVoice.Dry.SequenceEqual(ah.Dry) && !variedVoice.Dry.SequenceEqual(envelopeVoice.Dry) &&
    !breathVoice.Dry.SequenceEqual(variedVoice.Dry), "each comparison changes the signal");
var replay = AhVoice.Render(AhSettings.FromJson(breathSettings.ToJson()));
Check(replay.Dry.SequenceEqual(breathVoice.Dry) && replay.Source.SequenceEqual(breathVoice.Source),
    "v2 saved settings and seed reproduce both signals");
var changedSeed = Moving(3); changedSeed.Motion!.Seed++;
Check(!AhVoice.Render(changedSeed).Dry.SequenceEqual(breathVoice.Dry), "seed changes v2 variation");
double Rms(float[] a, int start, int length) => Math.Sqrt(a.Skip(start).Take(length).Average(v => (double)v * v));
Check(Rms(envelopeVoice.Dry, 0, 2400) < Rms(envelopeVoice.Dry, 24000, 2400) * 0.2 &&
    Rms(envelopeVoice.Dry, 93600, 2400) < Rms(envelopeVoice.Dry, 24000, 2400) * 0.2,
    "v2 envelope attenuates first and last 50 ms relative to sustain");
var uncolored = new MovingGlottalSource(variedSettings);
var colored = new MovingGlottalSource(breathSettings);
double difference = 0, maximumDifference = 0;
bool closedIntervalsMatch = true;
for (int i = 0; i < 96000; i++)
{
    double a = uncolored.Next(), b = colored.Next();
    difference += Math.Abs(a - b); maximumDifference = Math.Max(maximumDifference, Math.Abs(a - b));
    if ((a == 0) != (b == 0)) closedIntervalsMatch = false;
}
Check(closedIntervalsMatch && difference > 0 && maximumDifference <= breathSettings.Motion!.Breath,
    "breath changes open-phase flow without changing voiced timing");
var shortClip = Moving(3); shortClip.Seconds = 0.1;
Check(AhVoice.Render(shortClip).Dry is var shortDry && shortDry.Length == 4800 &&
    shortDry.All(float.IsFinite) && shortDry[0] == 0 && shortDry[^1] == 0,
    "short clip scales attack and release safely");
var invalidMotion = Moving(3); invalidMotion.Motion!.Breath = double.NaN;
Reject(() => AhVoice.Render(invalidMotion), "reject non-finite breath");
Reject(() => AhVoice.Render(new AhSettings { Model = "vvo-ah-tube-v2" }), "reject missing v2 motion settings");
Reject(() => AhVoice.Render(new AhSettings { Motion = VoiceMotion.Preset(1) }), "reject motion on v1 model");
Console.WriteLine("All source motion checks passed.");

var pressureSettings = PressureSettings.Preset();
var pressureTube = new FixedTract(pressureSettings);
double z = pressureTube.InputImpedance, area = 0.12e-4, cd = 0.7;
Check(Math.Abs(z - 1.2 * 343 / (0.8e-4)) < 1e-8, "SI acoustic input impedance");
double q = PressureGlottis.SolveFlow(800, z, area, cd);
Check(q > 0 && Math.Abs(z * q + PressureGlottis.AirDensity * q * q / (2 * cd * cd * area * area) - 800) < 1e-9,
    "pressure-flow boundary solves the quadratic loss relation");
Check(Math.Abs(PressureGlottis.SolveFlow(800, 0, area, cd) - cd * area * Math.Sqrt(1600 / PressureGlottis.AirDensity)) < 1e-12,
    "zero impedance recovers unloaded orifice flow");
Check(PressureGlottis.SolveFlow(0, z, area, cd) == 0 && PressureGlottis.SolveFlow(800, z, 0, cd) == 0 &&
    PressureGlottis.SolveFlow(-800, z, area, cd) == -q, "closed aperture and signed pressure gradient");
Check(PressureGlottis.SolveFlow(400, z, area, cd) < q && PressureGlottis.SolveFlow(800, z, area * 0.5, cd) < q,
    "reduced pressure or opening reduces flow");
var noReturnSettings = PressureSettings.Preset(false);
var coupledSource = new PressureGlottis(pressureSettings);
var openSource = new PressureGlottis(noReturnSettings);
double deltaFlow = 0, maxFlow = 0, maxIncoming = 0;
for (int i = 0; i < 96000; i++)
{
    double incoming = pressureTube.IncomingPressure;
    double flow = coupledSource.Next(incoming, z);
    double uncoupled = openSource.Next(incoming, z);
    deltaFlow += Math.Abs(flow - uncoupled);
    maxFlow = Math.Max(maxFlow, Math.Abs(flow));
    maxIncoming = Math.Max(maxIncoming, Math.Abs(incoming));
    pressureTube.TickFlow(flow);
}
Check(deltaFlow > 1e-3 && maxFlow > 0 && maxFlow < 0.002 && maxIncoming > 0 && maxIncoming < 10000,
    "returning pressure affects finite unnormalized glottal flow");
Console.WriteLine($"Pressure test peak flow {maxFlow * 1e6:F1} mL/s; peak returning pressure {maxIncoming:F1} Pa (model, not measurements)");
var pressureVoice = AhVoice.Render(pressureSettings);
var noReturnVoice = AhVoice.Render(noReturnSettings);
Check(new[] { pressureVoice, noReturnVoice }.All(r => new[] { r.Dry, r.Source }.All(s =>
    s.Length == 96000 && s[0] == 0 && s[^1] == 0 && s.All(float.IsFinite) &&
    s.Max(v => Math.Abs(v)) is > 0.1599f and <= 0.160001f)), "v3 output aligned, bounded and non-silent");
Check(!pressureVoice.Source.SequenceEqual(noReturnVoice.Source) && !pressureVoice.Dry.SequenceEqual(noReturnVoice.Dry),
    "coupling affects both source and dry output");
var pressureReplay = AhVoice.Render(AhSettings.FromJson(pressureSettings.ToJson()));
Check(pressureReplay.Source.SequenceEqual(pressureVoice.Source) && pressureReplay.Dry.SequenceEqual(pressureVoice.Dry),
    "v3 settings round-trip reproduces samples");
foreach (bool close in new[] { false, true })
{
    var zero = PressureSettings.Preset();
    if (close) zero.Pressure!.MaxAreaCm2 = 0; else zero.Pressure!.SubglottalPa = 0;
    var result = AhVoice.Render(zero);
    Check(result.Dry.All(v => v == 0) && result.Source.All(v => v == 0), close ? "closed glottis is silent from rest" : "zero pressure is silent from rest");
}
var stressPressure = PressureSettings.Preset();
stressPressure.Pressure!.SubglottalPa = 2000; stressPressure.Pressure.MaxAreaCm2 = 0.3;
stressPressure.AreasCm2 = Enumerable.Range(0, 24).Select(i => i % 2 == 0 ? 0.1 : 10).ToArray();
stressPressure.PitchHz = 300; stressPressure.PropagationGain = 0.9999;
Check(AhVoice.Render(stressPressure).Dry.All(float.IsFinite), "coupled extreme settings remain finite");
Reject(() => AhVoice.Render(new AhSettings { Model = "vvo-ah-tube-v3" }), "reject missing pressure settings");
pressureSettings.Pressure!.SubglottalPa = double.NaN;
Reject(() => AhVoice.Render(pressureSettings), "reject non-finite pressure");
Console.WriteLine("All pressure-flow checks passed.");

var v4Neutral = TractAcoustics.Preset(0); v4Neutral.PropagationGain = 0.998;
var neutralVoice = AhVoice.Render(v4Neutral);
Check(neutralVoice.Dry.SequenceEqual(pressureVoice.Dry) && neutralVoice.Source.SequenceEqual(pressureVoice.Source),
    "v4 neutral acoustics exactly preserve v3 coupled samples");
foreach (int stage in Enumerable.Range(0, 4))
{
    var s = TractAcoustics.Preset(stage);
    var r = AhVoice.Render(s);
    Check(s.Pressure!.CoupleReturningPressure && s.AreasCm2.SequenceEqual(new AhSettings().AreasCm2) &&
        r.Dry.Length == 96000 && r.Dry[0] == 0 && r.Dry[^1] == 0 &&
        r.Dry.All(float.IsFinite) && r.Source.All(float.IsFinite) && r.Dry.Max(Math.Abs) is > 0.1599f and <= 0.160001f,
        $"v4 preset {stage} retains coupling and geometry with bounded output");
    Check(!r.Dry.SequenceEqual(pressureVoice.Dry) && !r.Source.SequenceEqual(pressureVoice.Source),
        $"v4 preset {stage} modifies both radiated voice and glottal flow");
    var saved = AhVoice.Render(AhSettings.FromJson(s.ToJson()));
    Check(r.Dry.SequenceEqual(saved.Dry) && r.Source.SequenceEqual(saved.Source), $"v4 preset {stage} JSON reproducibility");
    s.Pressure.CoupleReturningPressure = false;
    Check(AhVoice.Render(s).Source.SequenceEqual(noReturnVoice.Source), $"v4 preset {stage} changes source only through return coupling");
    s.Pressure.SubglottalPa = 0;
    Check(AhVoice.Render(s).Dry.All(x => x == 0), $"v4 preset {stage} zero pressure remains silent");
}
var filteredTubeSettings = TractAcoustics.Preset(1);
filteredTubeSettings.AreasCm2 = Enumerable.Repeat(1.0, 24).ToArray();
var filteredTube = new FixedTract(filteredTubeSettings);
var filteredImpulse = Enumerable.Range(0, 8192).Select(i => filteredTube.Tick(i == 0 ? 1 : 0)).ToArray();
Check(filteredImpulse.Take(24).All(x => x == 0) && filteredImpulse[24] > 0 && filteredImpulse.Skip(7000).Max(Math.Abs) < 1e-12,
    "frequency-dependent lip boundary is causal and impulse decays");
filteredTubeSettings.Acoustics!.WallMix = 0.2;
filteredTubeSettings.Acoustics.LipMemory = 0.85;
var maxFilters = new FixedTract(filteredTubeSettings);
var maxFilterImpulse = Enumerable.Range(0, 8192).Select(i => maxFilters.Tick(i == 0 ? 1 : 0)).ToArray();
Check(maxFilterImpulse.All(double.IsFinite) && maxFilterImpulse.Skip(7000).Max(Math.Abs) < 1e-12,
    "maximum combined passive filters decay");
filteredTubeSettings.Acoustics.WallMix = double.NaN;
Reject(() => AhVoice.Render(filteredTubeSettings), "reject non-finite wall mix");
filteredTubeSettings.Acoustics.WallMix = 0;
filteredTubeSettings.Acoustics.LipMemory = 1;
Reject(() => AhVoice.Render(filteredTubeSettings), "reject invalid lip memory");
Reject(() => AhVoice.Render(new AhSettings { Acoustics = new TractAcoustics() }), "reject acoustics on legacy model");
Console.WriteLine("All tract acoustics checks passed.");

double MeasureFoldRate(double pressure, double stiffness, int steps)
{
    var folds = new TwoMassFolds(stiffness, steps);
    double last = 0;
    var starts = new List<int>();
    for (int i = 0; i < 72000; i++)
    {
        double flow = folds.Next(pressure);
        if (!double.IsFinite(flow) || flow < 0 || flow > 0.01) throw new Exception("Invalid raw flow");
        if (i >= 24000 && last == 0 && flow > 0) starts.Add(i);
        last = flow;
    }
    double amplitude = 0;
    for (int i = 0; i < 12000; i++)
    {
        folds.Next(0);
        if (i >= 11000) amplitude = Math.Max(amplitude, Math.Abs(folds.LowerGap - 0.00018) + Math.Abs(folds.UpperGap - 0.00014));
    }
    Check(amplitude < 1e-9, $"folds relax after pressure removal ({pressure}, {stiffness}, {steps})");
    return starts.Count < 2 ? 0 : 48000.0 * (starts.Count - 1) / (starts[^1] - starts[0]);
}
double baseRate = MeasureFoldRate(800, 1, 4);
Check(baseRate > 90 && baseRate < 200, "sustained reopening under constant pressure from rest");
Check(MeasureFoldRate(800, 1.4, 4) > baseRate * 1.05, "stiffness changes emergent rate");
Check(Math.Abs(MeasureFoldRate(800, 1, 8) - baseRate) < 1, "rate converges with smaller integration step");
Check(MeasureFoldRate(100, 1, 4) == 0, "low drive has no repeated closure");
Check(TwoMassVoice.Render(0, 1).Dry.All(x => x == 0), "no drive gives silence");
var mechanical = TwoMassVoice.Render(800, 1);
Check(mechanical.Dry.All(x => float.IsFinite(x) && Math.Abs(x) <= 0.160001) &&
    mechanical.Dry.Max(Math.Abs) > 0.01 && mechanical.Dry.TakeLast(2400).Max(Math.Abs) < 1e-6, "bounded voice and tail");
Check(mechanical.Dry.SequenceEqual(TwoMassVoice.Render(800, 1).Dry), "two-mass repeatability");
Reject(() => new TwoMassFolds(double.NaN), "reject invalid stiffness");
Reject(() => new TwoMassFolds().Next(-1), "reject negative breath pressure");

double expiredMl = 0, peakPa = 0, endPushPa = 0, previousMl = FirstCry.ReserveMl;
bool balanced = true;
var eventsV6 = new List<int>();
double lastMlPerSec = 0;
var cry = FirstCry.Render(1, true, (i, pressure, remaining, flow) =>
{
    balanced &= remaining >= 0 && remaining <= previousMl && flow >= 0 &&
        Math.Abs(remaining + expiredMl - FirstCry.ReserveMl) < 1e-8;
    previousMl = remaining;
    expiredMl += flow / AhSettings.SampleRate;
    peakPa = Math.Max(peakPa, pressure);
    if (i == AhSettings.SampleRate) endPushPa = pressure;
    if (i > 0 && lastMlPerSec == 0 && flow > 0) eventsV6.Add(i);
    lastMlPerSec = flow;
});
Check(balanced && expiredMl > 0 && expiredMl <= FirstCry.ReserveMl, "finite breath conserves air");
Check(endPushPa > 0 && endPushPa < peakPa * 0.8, "flow unloads reservoir during effort");
Check(eventsV6.Count > 300 && eventsV6[^1] < 1.6 * AhSettings.SampleRate, "small folds start and stop");
var longCry = FirstCry.Render(1, false);
Check(cry.Source.SequenceEqual(longCry.Source) && !cry.Dry.SequenceEqual(longCry.Dry), "tract comparison isolates resonance");
Check(FirstCry.Render(0).Dry.All(x => x == 0), "zero effort is silent");
double strongMl = 0;
var strongCry = FirstCry.Render(1.45, true, (_, _, _, flow) => strongMl += flow / AhSettings.SampleRate);
Check(strongMl > expiredMl && strongMl <= FirstCry.ReserveMl, "stronger effort expels more air");
Check(new[] { cry, longCry, strongCry }.All(a => a.Dry.Length == 96000 &&
    a.Dry.All(x => float.IsFinite(x) && Math.Abs(x) <= 0.130001) &&
    a.Dry.Max(Math.Abs) > 0.01 && a.Dry.TakeLast(2400).Max(Math.Abs) < 1e-6), "cry amplitude and release");
Reject(() => FirstCry.Render(double.NaN), "reject nonfinite effort");
Reject(() => FirstCry.Render(1.61), "reject excessive effort");

double maxLip = 0, finalLip = 0, maxJawLag = 0;
int maxLipAt = 0;
bool validMotion = true;
var movingMouth = FirstCry.RenderMouth(1.45, MouthMode.Moving, (i, p, j, t, a) =>
{
    validMotion &= j >= 0 && j <= 1 && t >= 0 && t <= 1 && a >= 0.16 && a <= 1.401;
    if (a > maxLip) { maxLip = a; maxLipAt = i; }
    maxJawLag = Math.Max(maxJawLag, j - t);
    finalLip = a;
});
var wallMouth = FirstCry.RenderMouth(1.45, MouthMode.MovingWithWall);
var restMouth = FirstCry.RenderMouth(1.45, MouthMode.Rest);
var openMouth = FirstCry.RenderMouth(1.45, MouthMode.Open);
var mouths = new[] { restMouth, openMouth, movingMouth, wallMouth };
Check(validMotion && maxLip > 1.3 && finalLip < 0.161, "mouth opens and returns to rest");
Check(maxLipAt > 4800 && maxLipAt < 24000 && maxJawLag > 0.1, "delayed lip and tongue response");
Check(mouths.All(m => strongCry.Source.SequenceEqual(m.Source)), "mouth variants preserve V6 strong drive");
Check(mouths.All(m => m.Dry.All(x => float.IsFinite(x) && Math.Abs(x) <= 0.130001) &&
    m.Dry.Max(Math.Abs) > 0.01 && m.Dry.TakeLast(2400).Max(Math.Abs) < 1e-6), "mouth signals bounded and settle");
Check(!restMouth.Dry.SequenceEqual(openMouth.Dry) && !movingMouth.Dry.SequenceEqual(openMouth.Dry), "geometry affects output");
Check(!wallMouth.Dry.SequenceEqual(movingMouth.Dry), "elastic wall alters output");
Check(FirstCry.RenderMouth(0, MouthMode.MovingWithWall).Dry.All(x => x == 0), "silent wall at rest");
Check(FirstCry.RenderMouth(1.6, MouthMode.MovingWithWall).Dry.All(float.IsFinite), "wall stable at maximum effort");
Reject(() => FirstCry.RenderMouth(1, (MouthMode)99), "reject unknown mouth mode");

foreach (bool varying in new[] { false, true })
{
    const int rateV8 = AhSettings.SampleRate;
    const double volume = CryBreathing.MlPerKg * 3.2;
    double balance = volume, firstVolume = 0, peakPressure = 0, minStiff = 2, maxStiff = 0;
    bool conserved = true;
    int refills = 0;
    var breaths = FirstCry.RenderBreaths(varying, observe: s =>
    {
        bool outward = s.Index % CryBreathing.Cycle < CryBreathing.Exhale;
        balance -= s.FlowMlPerSec / rateV8;
        conserved &= Math.Abs(balance - s.AvailableMl) < 1e-8 && s.AvailableMl >= 0 &&
            s.AvailableMl <= volume && (outward ? s.FlowMlPerSec >= 0 : s.FlowMlPerSec <= 0 && s.PressurePa == 0);
        if (s.Index < CryBreathing.Exhale) firstVolume += s.FlowMlPerSec / rateV8;
        if ((s.Index + 1) % CryBreathing.Cycle == 0 && Math.Abs(s.AvailableMl - volume) < 1e-8) refills++;
        peakPressure = Math.Max(peakPressure, s.PressurePa);
        minStiff = Math.Min(minStiff, s.Stiffness);
        maxStiff = Math.Max(maxStiff, s.Stiffness);
    });
    string tag = varying ? "variable tension" : "release";
    Check(conserved && refills == 3 && firstVolume > volume * 0.7 && firstVolume < volume, tag + " volume balance");
    Check(peakPressure > 1500 && peakPressure <= 1800 && (varying ? maxStiff - minStiff > 0.3 : maxStiff == minStiff),
        tag + " pressure and tension");
    Check(breaths.Dry.Length == 3 * CryBreathing.Cycle && breaths.Dry.All(x => float.IsFinite(x) &&
        Math.Abs(x) < 0.13001), tag + " bounded cycles");
    foreach (var breath in breaths.Dry.Chunk(CryBreathing.Cycle))
    {
        double[] levels = breath.Take(CryBreathing.Exhale).Chunk(rateV8 / 20)
            .Select(b => Math.Sqrt(b.Average(x => (double)x * x))).ToArray();
        double loud = levels.Max();
        Check(loud > 0.01 && Array.IndexOf(levels, loud) < 3 && levels[0] > loud * 0.6 &&
            levels[10] < loud * 0.4 && levels[18] < loud * 0.05 &&
            levels.Skip(19).Max() < loud * 0.015, tag + " early peak and gentle release");
        Check(breath.Skip(CryBreathing.Exhale).Max(Math.Abs) < 1e-5, tag + " quiet refill");
    }
}
foreach (double kg in new[] { 2.5, 4.5 })
    Check(FirstCry.RenderBreaths(true, 1, kg).Dry.All(float.IsFinite), "breath range " + kg);
Reject(() => FirstCry.RenderBreaths(count: 0), "reject empty breath sequence");
Reject(() => FirstCry.RenderBreaths(weightKg: double.NaN), "reject invalid mass");
