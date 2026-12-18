using System.Security.Cryptography;
using System.Text.Json;
using VVO.Core;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: VVO.Render <output-directory>");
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
return 0;
