using System;
using System.IO;
using System.Text;

namespace VVO.Core
{
    public static class WaveFile
    {
        /// <summary>Writes mono 16-bit PCM; invalid samples fail before touching output.</summary>
        public static void WriteMono16(string path, float[] samples, int sampleRate)
        {
            if (samples == null) throw new ArgumentNullException(nameof(samples));
            if (sampleRate < 8000 || sampleRate > 192000)
                throw new ArgumentOutOfRangeException(nameof(sampleRate));
            int dataBytes = checked(samples.Length * 2);
            int riffBytes = checked(36 + dataBytes);
            foreach (float value in samples)
                if (float.IsNaN(value) || float.IsInfinity(value) || value < -1 || value > 1)
                    throw new ArgumentException("PCM samples must be finite and within [-1, 1].", nameof(samples));

            using (var writer = new BinaryWriter(File.Create(path), Encoding.ASCII))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(riffBytes);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(sampleRate);
                writer.Write(sampleRate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(dataBytes);
                foreach (float value in samples)
                    writer.Write((short)Math.Round(value * 32767.0));
            }
        }
    }
}
