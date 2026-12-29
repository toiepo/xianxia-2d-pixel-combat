using Godot;

namespace GameClient.Audio;

public enum AudioLoadSource
{
    None,
    LoadedOgg,
    LoadedWav
}

/// <summary>
/// Loads real .wav and .ogg audio streams from disk (for F5 Hot-Reload) or res:// (for Android exports).
/// Parses RIFF chunks properly and sets exact LoopBegin/LoopEnd sample indices for looping BGM WAVs.
/// </summary>
public static class AudioStreamLoader
{
    public static AudioStream? LoadAudio(string baseDir, string trackName, bool loop, string? resFallbackDir = null)
        => LoadAudioWithSource(baseDir, trackName, loop, out _, resFallbackDir);

    public static AudioStream? LoadAudioWithSource(
        string baseDir,
        string trackName,
        bool loop,
        out AudioLoadSource source,
        string? resFallbackDir = null)
    {
        source = AudioLoadSource.None;
        foreach (var ext in new[] { ".ogg", ".wav" })
        {
            if (ext == ".ogg" && !string.IsNullOrEmpty(baseDir))
            {
                string absOgg = Path.Combine(baseDir, trackName + ext);
                if (File.Exists(absOgg))
                {
                    var oggFromFile = LoadOggFile(absOgg, loop);
                    if (oggFromFile is not null)
                    {
                        source = AudioLoadSource.LoadedOgg;
                        return oggFromFile;
                    }
                }
            }

            byte[]? bytes = TryReadFileBytes(baseDir, trackName + ext, resFallbackDir);
            if (bytes is null || bytes.Length == 0) continue;

            var stream = ext == ".ogg"
                ? LoadOgg(bytes, loop)
                : LoadPcmWav(bytes, loop);
            if (stream is not null)
            {
                source = ext == ".ogg" ? AudioLoadSource.LoadedOgg : AudioLoadSource.LoadedWav;
                return stream;
            }
        }
        return null;
    }

    public static string? ResolveAudioSubdir(string assetsRoot, string upperName, string lowerName)
    {
        if (string.IsNullOrEmpty(assetsRoot)) return null;
        string pUpper = Path.Combine(assetsRoot, "Audio", upperName);
        if (Directory.Exists(pUpper)) return pUpper;
        string pLower = Path.Combine(assetsRoot, "Audio", lowerName);
        if (Directory.Exists(pLower)) return pLower;
        return pLower;
    }

    public static AudioStreamWav? LoadPcmWav(byte[] bytes, bool loop)
    {
        try
        {
            if (bytes.Length < 44) return null;
            if (bytes[0] != 'R' || bytes[1] != 'I' || bytes[2] != 'F' || bytes[3] != 'F') return null;
            if (bytes[8] != 'W' || bytes[9] != 'A' || bytes[10] != 'V' || bytes[11] != 'E') return null;

            int pos = 12;
            short audioFormat = 1;
            short channels = 1;
            int sampleRate = 22050;
            short bitsPerSample = 16;
            int dataOffset = -1;
            int dataSize = 0;

            while (pos + 8 <= bytes.Length)
            {
                uint chunkId = BitConverter.ToUInt32(bytes, pos);
                int chunkSize = BitConverter.ToInt32(bytes, pos + 4);
                int chunkDataPos = pos + 8;
                if (chunkSize < 0 || chunkDataPos + chunkSize > bytes.Length)
                    chunkSize = System.Math.Max(0, bytes.Length - chunkDataPos);

                // "fmt " = 0x20746D66, "data" = 0x61746164
                if (chunkId == 0x20746D66 && chunkSize >= 16)
                {
                    audioFormat = BitConverter.ToInt16(bytes, chunkDataPos);
                    channels = BitConverter.ToInt16(bytes, chunkDataPos + 2);
                    sampleRate = BitConverter.ToInt32(bytes, chunkDataPos + 4);
                    bitsPerSample = BitConverter.ToInt16(bytes, chunkDataPos + 14);
                }
                else if (chunkId == 0x61746164)
                {
                    dataOffset = chunkDataPos;
                    dataSize = chunkSize;
                    break;
                }

                pos = chunkDataPos + chunkSize + (chunkSize & 1);
            }

            if (audioFormat != 1 || dataOffset < 0 || dataSize <= 0 || channels <= 0 || sampleRate <= 0)
                return null;
            if (bitsPerSample != 8 && bitsPerSample != 16)
                return null;

            var pcm = new byte[dataSize];
            Buffer.BlockCopy(bytes, dataOffset, pcm, 0, dataSize);

            int bytesPerSamplePerChannel = (bitsPerSample / 8) * channels;
            int totalSamples = bytesPerSamplePerChannel > 0 ? dataSize / bytesPerSamplePerChannel : 0;

            var wav = new AudioStreamWav
            {
                Format = bitsPerSample == 8 ? AudioStreamWav.FormatEnum.Format8Bits : AudioStreamWav.FormatEnum.Format16Bits,
                MixRate = sampleRate,
                Stereo = channels >= 2,
                Data = pcm
            };

            if (loop && totalSamples > 0)
            {
                wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
                wav.LoopBegin = 0;
                wav.LoopEnd = totalSamples;
            }
            return wav;
        }
        catch { return null; }
    }

    private static AudioStream? LoadOggFile(string absPath, bool loop)
    {
        try
        {
            var ogg = AudioStreamOggVorbis.LoadFromFile(absPath);
            if (ogg is not null)
                ogg.Loop = loop;
            return ogg;
        }
        catch { return null; }
    }

    private static AudioStream? LoadOgg(byte[] bytes, bool loop)
    {
        try
        {
            var ogg = AudioStreamOggVorbis.LoadFromBuffer(bytes);
            if (ogg is not null)
                ogg.Loop = loop;
            return ogg;
        }
        catch { return null; }
    }

    private static byte[]? TryReadFileBytes(string baseDir, string fileName, string? resFallbackDir)
    {
        if (!string.IsNullOrEmpty(baseDir))
        {
            string absPath = Path.Combine(baseDir, fileName);
            if (File.Exists(absPath))
            {
                try { return File.ReadAllBytes(absPath); }
                catch { /* fall through */ }
            }
        }

        if (!string.IsNullOrEmpty(resFallbackDir))
        {
            string resPath = resFallbackDir.TrimEnd('/') + "/" + fileName;
            if (Godot.FileAccess.FileExists(resPath))
            {
                var buf = Godot.FileAccess.GetFileAsBytes(resPath);
                if (buf is not null && buf.Length > 0)
                    return buf;
            }
        }
        return null;
    }
}
