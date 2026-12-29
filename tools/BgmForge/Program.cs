using System.Diagnostics;
using BgmForge.Dsp;
using BgmForge.Sequencer;
using BgmForge.Tracks;

string repoRoot = ResolveRepoRoot();
string rawAudioDir = Path.Combine(repoRoot, "Assets", "Raw", "Audio");
string wavDir = Path.Combine(rawAudioDir, "BGM_Generated");
string oggDir = Path.Combine(repoRoot, "Assets", "Audio", "BGM");

Directory.CreateDirectory(wavDir);
Directory.CreateDirectory(oggDir);
string gdignorePath = Path.Combine(rawAudioDir, ".gdignore");
if (!File.Exists(gdignorePath))
{
    File.WriteAllText(gdignorePath, string.Empty);
}

var jobs = new (string Name, SongBuilder Song, double WetMix, double RoomSize, double Damping)[]
{
    MenuAndDuelTracks.BuildMenu(),
    MenuAndDuelTracks.BuildDuelCalm(),
    MenuAndDuelTracks.BuildDuelFierce(),
    BossTracks.BuildBossPhase1(),
    BossTracks.BuildBossPhase2(),
};

Console.WriteLine($"BgmForge -> RepoRoot: {repoRoot}");
Console.WriteLine($"{"Track",-18} {"Dur(s)",8} {"OGG(KB)",9} {"Est.LUFS",9} {"Peak(dB)",9} {"Seam(dB)",9}  Status");
Console.WriteLine(new string('-', 76));

bool hasError = false;
foreach (var job in jobs)
{
    ReverbAndMastering.ApplyStereoHallReverb(job.Song.Buffer, job.WetMix, job.RoomSize, job.Damping);
    var (outL, outR, stats) = ReverbAndMastering.MasterAndAnalyze(job.Song.Buffer, targetLufs: -14.0, ceilingDbfs: -1.5);

    string wavPath = Path.Combine(wavDir, job.Name + ".wav");
    string oggPath = Path.Combine(oggDir, job.Name + ".ogg");
    WavWriter.WriteStereo16Bit(wavPath, outL, outR);

    bool ok = EncodeOggWithFfmpeg(wavPath, oggPath);
    long kb = ok && File.Exists(oggPath) ? (new FileInfo(oggPath).Length + 1023) / 1024 : 0;
    string status = ok && stats.PeakDbfs <= -1.49 ? "OK" : "CHECK";
    if (status != "OK") hasError = true;

    Console.WriteLine(
        $"{job.Name,-18} {stats.DurationSec,8:F2} {kb,9} {stats.EstimatedLufs,9:F2} {stats.PeakDbfs,9:F2} {stats.LoopSeamDeltaDb,9:F1}  {status}");
}

return hasError ? 1 : 0;

static string ResolveRepoRoot()
{
    string? dir = Directory.GetCurrentDirectory();
    while (!string.IsNullOrEmpty(dir))
    {
        if (Directory.Exists(Path.Combine(dir, "Assets")) && File.Exists(Path.Combine(dir, "XianxiaCombat.sln")))
        {
            return dir;
        }
        dir = Directory.GetParent(dir)?.FullName;
    }

    dir = AppContext.BaseDirectory;
    while (!string.IsNullOrEmpty(dir))
    {
        if (Directory.Exists(Path.Combine(dir, "Assets")) && File.Exists(Path.Combine(dir, "XianxiaCombat.sln")))
        {
            return dir;
        }
        dir = Directory.GetParent(dir)?.FullName;
    }

    throw new DirectoryNotFoundException("Could not locate repository root containing Assets/ and XianxiaCombat.sln.");
}

static bool EncodeOggWithFfmpeg(string wavPath, string oggPath)
{
    var psi = new ProcessStartInfo
    {
        FileName = "ffmpeg",
        Arguments = $"-y -loglevel error -i \"{wavPath}\" -ar 44100 -ac 2 -c:a libvorbis -q:a 6 \"{oggPath}\"",
        UseShellExecute = false,
        RedirectStandardError = true,
        CreateNoWindow = true,
    };

    try
    {
        using var proc = Process.Start(psi);
        if (proc == null) return false;
        string stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        if (proc.ExitCode != 0)
        {
            Console.Error.WriteLine($"ffmpeg failed for {Path.GetFileName(oggPath)}: {stderr}");
            return false;
        }
        return true;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Failed to launch ffmpeg: {ex.Message}");
        return false;
    }
}
