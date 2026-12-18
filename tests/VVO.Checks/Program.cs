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
