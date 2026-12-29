using System.Text;

namespace BgmForge.Dsp;

/// <summary>
/// Writes standard RIFF PCM 16-bit Stereo 44.1 kHz WAV files with subtle TPDF dithering.
/// </summary>
public static class WavWriter
{
    public static void WriteStereo16Bit(string path, double[] left, double[] right, ulong ditherSeed = 0xD174E2026UL)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        int frameCount = left.Length;
        int dataBytes = frameCount * 2 * sizeof(short);
        var rng = new SeededRng(ditherSeed);

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var bw = new BinaryWriter(fs, Encoding.ASCII);

        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));

        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);                       // PCM chunk size
        bw.Write((short)1);                 // PCM format
        bw.Write((short)2);                 // Stereo
        bw.Write(StereoBuffer.SampleRate);  // 44100 Hz
        bw.Write(StereoBuffer.SampleRate * 4); // Byte rate
        bw.Write((short)4);                 // Block align
        bw.Write((short)16);                // Bits per sample

        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);

        for (int i = 0; i < frameCount; i++)
        {
            bw.Write(ToPcm16(left[i], rng));
            bw.Write(ToPcm16(right[i], rng));
        }
    }

    private static short ToPcm16(double sample, SeededRng rng)
    {
        // Subtle TPDF dither (±1 LSB).
        double dither = (rng.NextDouble() - rng.NextDouble()) / 32768.0;
        double scaled = Math.Round((sample + dither) * 32767.0);
        return (short)Math.Clamp(scaled, -32767.0, 32767.0);
    }
}
