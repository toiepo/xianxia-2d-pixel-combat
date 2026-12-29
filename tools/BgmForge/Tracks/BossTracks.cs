using BgmForge.Dsp;
using BgmForge.Sequencer;

namespace BgmForge.Tracks;

public static class BossTracks
{
    public static (string Name, SongBuilder Song, double WetMix, double RoomSize, double Damping) BuildBossPhase1()
    {
        // D Hirajoshi / Phrygian (D, Eb, G, A, Bb), 132 BPM, 24 bars (A: 0-7, B: 8-15, C: 16-23)
        var s = new SongBuilder(132.0, 24, 0x4040DUL);
        var buf = s.Buffer;
        int step16 = s.SamplesPerBeat / 4;

        double[][] padChords =
        {
            new[] { 38.0, 45.0, 50.0, 51.0 }, // Dm(b2)
            new[] { 39.0, 46.0, 51.0, 55.0 }, // Eb
            new[] { 43.0, 50.0, 55.0, 58.0 }, // Gm
            new[] { 45.0, 51.0, 57.0, 58.0 }, // A phrygian tension
        };
        int[] bassCycle = { 38, 38, 39, 43, 38, 46, 45, 39 };

        for (int bar = 0; bar < 24; bar++)
        {
            bool isC = bar >= 16;
            bool isA = bar < 8;
            int bass = bassCycle[bar % bassCycle.Length];

            // Dark Strings ominous bed (2-bar phrasing).
            if (bar % 2 == 0)
            {
                BowedAndWind.RenderDarkStringsPad(buf, s.BarBeatToSample(bar, 0.0), padChords[(bar / 2) % 4], s.BeatsToSec(8.2), isC ? 0.78 : 0.65, isC ? 1050.0 : 880.0, 0.19);
            }

            // Heavy marching Taiko.
            Percussion.RenderTaiko(buf, s.BarBeatToSample(bar, 0.0), s.Humanize(1.0, 0), -0.06, 0.54, 134.0, 44.0);
            Percussion.RenderTaiko(buf, s.BarBeatToSample(bar, 2.0), s.Humanize(0.90, 2), 0.06, 0.48, 138.0, 46.0);
            if (!isA)
            {
                Percussion.RenderTanggu(buf, s.BarBeatToSample(bar, 1.0), 0.74, -0.22, 0.27, 0.92);
                Percussion.RenderTanggu(buf, s.BarBeatToSample(bar, 3.0), 0.80, 0.20, 0.29, 0.98);
            }
            if (isC)
            {
                Percussion.RenderTaiko(buf, s.BarBeatToSample(bar, 3.0), 0.78, 0.0, 0.42, 140.0, 48.0);
                Percussion.RenderTanggu(buf, s.BarBeatToSample(bar, 3.5), 0.76, -0.18, 0.26, 1.05);
                PluckedInstruments.RenderPipaTremolo(buf, s.BarBeatToSample(bar, 0.0), bass + 24, 16, step16, 0.58, 0.28, 0.19);
            }

            if (bar % 8 == 0)
            {
                Percussion.RenderBronzeGong(buf, s.BarBeatToSample(bar, 0.0), 0.82, 92.0, 4.0, 0.0, 0.24);
            }

            // Deep Guqin bass hits with ominous Phrygian slides.
            double glide = (bar % 4 == 2) ? -1.0 : 0.0;
            PluckedInstruments.RenderGuqin(buf, s.BarBeatToSample(bar, 0.0), bass, s.BeatsToSec(3.5), 0.88, glide, -0.18, 0.36);
            if (bar % 2 == 1)
                PluckedInstruments.RenderGuqin(buf, s.BarBeatToSample(bar, 2.5), bass + 1, s.BeatsToSec(1.4), 0.66, -1.0, 0.16, 0.28);
        }

        // Expressive Erhu emphasizing Phrygian half-steps Eb->D and Bb->A.
        double prev = 62;
        (int Bar, double Beat, double Beats, double Midi)[] erhu =
        {
            // B (8-15)
            (8, 0.0, 2.0, 62), (8, 2.0, 1.0, 63), (8, 3.0, 1.0, 62),
            (9, 0.0, 1.5, 67), (9, 1.5, 1.0, 70), (9, 2.5, 1.5, 69),
            (10, 0.0, 2.0, 63), (10, 2.0, 2.0, 62),
            (11, 0.0, 1.5, 70), (11, 1.5, 1.0, 69), (11, 2.5, 1.5, 67),
            (12, 0.0, 1.0, 62), (12, 1.0, 1.0, 63), (12, 2.0, 2.0, 69),
            (13, 0.0, 1.5, 70), (13, 1.5, 0.5, 69), (13, 2.0, 2.0, 67),
            (14, 0.0, 1.5, 63), (14, 1.5, 1.0, 62), (14, 2.5, 1.5, 58),
            (15, 0.0, 3.7, 57),
            // C (16-23) higher climax
            (16, 0.0, 1.5, 74), (16, 1.5, 0.5, 75), (16, 2.0, 2.0, 74),
            (17, 0.0, 1.0, 79), (17, 1.0, 1.0, 82), (17, 2.0, 2.0, 81),
            (18, 0.0, 1.5, 75), (18, 1.5, 0.5, 74), (18, 2.0, 2.0, 69),
            (19, 0.0, 2.0, 70), (19, 2.0, 2.0, 69),
            (20, 0.0, 1.0, 74), (20, 1.0, 1.0, 75), (20, 2.0, 1.0, 79), (20, 3.0, 1.0, 81),
            (21, 0.0, 1.5, 82), (21, 1.5, 0.5, 81), (21, 2.0, 2.0, 79),
            (22, 0.0, 1.0, 75), (22, 1.0, 1.0, 74), (22, 2.0, 1.0, 70), (22, 3.0, 1.0, 69),
            (23, 0.0, 3.7, 62),
        };
        foreach (var n in erhu)
        {
            BowedAndWind.RenderErhu(buf, s.BarBeatToSample(n.Bar, n.Beat), n.Midi, prev, s.BeatsToSec(n.Beats + 0.10), 0.88, 0.06, 0.28);
            prev = n.Midi;
        }

        return ("bgm_boss_p1", s, 0.29, 0.86, 0.39);
    }

    public static (string Name, SongBuilder Song, double WetMix, double RoomSize, double Damping) BuildBossPhase2()
    {
        // D Harmonic Minor / Phrygian Dominant (D, Eb, F#, G, A, Bb, C#), 168 BPM, 32 bars
        var s = new SongBuilder(168.0, 32, 0x5050EUL);
        var buf = s.Buffer;
        int step16 = s.SamplesPerBeat / 4;

        int[] roots = { 38, 38, 39, 42, 43, 45, 46, 49 }; // D, D, Eb, F#, G, A, Bb, C#
        int[] shredPattern = { 62, 63, 66, 67, 69, 67, 66, 63 };

        for (int bar = 0; bar < 32; bar++)
        {
            int root = roots[bar % roots.Length];
            bool sectionB = bar >= 8 && bar < 16;
            bool sectionCD = bar >= 16;

            // Relentless double-kick + Taiko.
            for (int beat = 0; beat < 4; beat++)
            {
                Percussion.RenderKick(buf, s.BarBeatToSample(bar, beat), s.Humanize(0.95, beat), -0.04, 0.42);
                Percussion.RenderKick(buf, s.BarBeatToSample(bar, beat + 0.5), 0.78, 0.04, 0.36);
            }
            Percussion.RenderTaiko(buf, s.BarBeatToSample(bar, 0.0), 1.0, -0.10, 0.50, 145.0, 44.0);
            Percussion.RenderTaiko(buf, s.BarBeatToSample(bar, 2.0), 0.92, 0.10, 0.46, 142.0, 46.0);
            Percussion.RenderTanggu(buf, s.BarBeatToSample(bar, 1.0), 0.82, -0.24, 0.28, 1.06);
            Percussion.RenderTanggu(buf, s.BarBeatToSample(bar, 3.0), 0.86, 0.24, 0.30, 1.12);

            if (bar % 8 == 0)
            {
                Percussion.RenderBronzeGong(buf, s.BarBeatToSample(bar, 0.0), 0.90, 96.0, 3.8, 0.0, 0.24);
            }
            if (bar == 31)
            {
                for (int k = 0; k < 8; k++)
                    Percussion.RenderTaiko(buf, s.BarBeatToSample(bar, k * 0.5), 0.68 + k * 0.05, (k % 2 == 0 ? -0.18 : 0.18), 0.40);
            }

            // Urgent 1/8 dark strings ostinato (lowpass warm so combat SFX stay crisp).
            for (int e = 0; e < 8; e++)
            {
                double chordTop = root + ((e % 2 == 0) ? 12 : 19);
                BowedAndWind.RenderDarkStringsPad(
                    buf,
                    s.BarBeatToSample(bar, e * 0.5),
                    new[] { (double)root, chordTop },
                    s.BeatsToSec(0.55),
                    e % 2 == 0 ? 0.72 : 0.58,
                    1120.0,
                    0.18);
            }

            // Pipa 1/16 shredding motif in B and D.
            if (sectionB || bar >= 24)
            {
                for (int k = 0; k < 8; k++)
                {
                    int pNote = shredPattern[(k + bar) % shredPattern.Length];
                    PluckedInstruments.RenderPipaTremolo(buf, s.BarBeatToSample(bar, k * 0.5), pNote, 2, step16, 0.72, k % 2 == 0 ? -0.32 : 0.32, 0.22);
                }
            }
            else if (sectionCD)
            {
                PluckedInstruments.RenderPipaTremolo(buf, s.BarBeatToSample(bar, 0.0), root + 24, 16, step16, 0.54, 0.30, 0.17);
            }
        }

        // Soaring high-register Erhu solo in C (16-23) & Blood Moon finale D (24-31).
        double prev = 74;
        (int Bar, double Beat, double Beats, double Midi)[] erhuSolo =
        {
            (16, 0.0, 1.0, 74), (16, 1.0, 0.5, 75), (16, 1.5, 0.5, 78), (16, 2.0, 2.0, 79),
            (17, 0.0, 1.0, 81), (17, 1.0, 1.0, 82), (17, 2.0, 2.0, 81),
            (18, 0.0, 1.0, 79), (18, 1.0, 1.0, 78), (18, 2.0, 1.0, 75), (18, 3.0, 1.0, 74),
            (19, 0.0, 3.6, 85),
            (20, 0.0, 1.0, 86), (20, 1.0, 1.0, 82), (20, 2.0, 1.0, 81), (20, 3.0, 1.0, 79),
            (21, 0.0, 1.5, 78), (21, 1.5, 0.5, 79), (21, 2.0, 2.0, 81),
            (22, 0.0, 1.0, 82), (22, 1.0, 1.0, 81), (22, 2.0, 1.0, 78), (22, 3.0, 1.0, 75),
            (23, 0.0, 3.6, 74),
            // D (24-31) All-out Blood Moon crescendo
            (24, 0.0, 1.0, 86), (24, 1.0, 1.0, 85), (24, 2.0, 1.0, 82), (24, 3.0, 1.0, 81),
            (25, 0.0, 2.0, 78), (25, 2.0, 2.0, 79),
            (26, 0.0, 1.0, 81), (26, 1.0, 1.0, 82), (26, 2.0, 1.0, 85), (26, 3.0, 1.0, 86),
            (27, 0.0, 3.6, 86),
            (28, 0.0, 1.0, 82), (28, 1.0, 1.0, 81), (28, 2.0, 1.0, 79), (28, 3.0, 1.0, 78),
            (29, 0.0, 1.5, 75), (29, 1.5, 0.5, 78), (29, 2.0, 2.0, 81),
            (30, 0.0, 1.0, 85), (30, 1.0, 1.0, 82), (30, 2.0, 1.0, 79), (30, 3.0, 1.0, 75),
            (31, 0.0, 3.6, 74),
        };
        foreach (var n in erhuSolo)
        {
            BowedAndWind.RenderErhu(buf, s.BarBeatToSample(n.Bar, n.Beat), n.Midi, prev, s.BeatsToSec(n.Beats + 0.08), 0.92, 0.0, 0.28);
            prev = n.Midi;
        }

        return ("bgm_boss_p2", s, 0.26, 0.84, 0.40);
    }
}
