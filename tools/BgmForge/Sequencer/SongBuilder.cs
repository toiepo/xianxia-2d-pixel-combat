using BgmForge.Dsp;

namespace BgmForge.Sequencer;

/// <summary>
/// Tempo-aware musical sequencer with 2-bar reverb tail support and subtle beat velocity humanization.
/// </summary>
public sealed class SongBuilder
{
    public double Bpm { get; }
    public int BeatsPerBar { get; }
    public int Bars { get; }
    public double SecondsPerBeat { get; }
    public int SamplesPerBeat { get; }
    public StereoBuffer Buffer { get; }

    public SongBuilder(double bpm, int bars, ulong seed, int beatsPerBar = 4, int tailBars = 2)
    {
        Bpm = bpm;
        Bars = bars;
        BeatsPerBar = beatsPerBar;
        SecondsPerBeat = 60.0 / bpm;
        SamplesPerBeat = (int)Math.Round(SecondsPerBeat * StereoBuffer.SampleRate);

        int loopSamples = SamplesPerBeat * BeatsPerBar * Bars;
        int tailSamples = SamplesPerBeat * BeatsPerBar * tailBars;
        Buffer = new StereoBuffer(loopSamples, tailSamples, seed);
    }

    public int BeatToSample(double beat) => (int)Math.Round(beat * SamplesPerBeat);

    public int BarBeatToSample(int bar, double beatInBar) => BeatToSample(bar * BeatsPerBar + beatInBar);

    public int Step16ToSample(int bar, double step16) => BarBeatToSample(bar, step16 * 0.25);

    public double BeatsToSec(double beats) => beats * SecondsPerBeat;

    public double Humanize(double baseVel, int beatIndex)
    {
        int beatInBar = ((beatIndex % BeatsPerBar) + BeatsPerBar) % BeatsPerBar;
        double metricWeight = beatInBar switch
        {
            0 => 1.07,
            2 => 1.02,
            _ => 0.92
        };
        double micro = Buffer.Rng.NextRange(0.94, 1.06);
        return Math.Clamp(baseVel * metricWeight * micro, 0.08, 1.2);
    }

    public double MicroOffset(double maxBeats = 0.015)
        => Buffer.Rng.NextRange(-maxBeats, maxBeats);
}
