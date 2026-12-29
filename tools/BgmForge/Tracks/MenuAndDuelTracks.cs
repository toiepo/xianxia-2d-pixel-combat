using BgmForge.Dsp;
using BgmForge.Sequencer;

namespace BgmForge.Tracks;

public static class MenuAndDuelTracks
{
    public static (string Name, SongBuilder Song, double WetMix, double RoomSize, double Damping) BuildMenu()
    {
        // D Minor Pentatonic, 78 BPM, 16 bars (A: 0-3, B: 4-11, C: 12-15)
        var s = new SongBuilder(78.0, 16, 0x1010AUL);
        var buf = s.Buffer;

        int[][] arpChords =
        {
            new[] { 50, 57, 62, 65, 69, 74 }, // Dm
            new[] { 48, 55, 60, 62, 67, 72 }, // Csus2
            new[] { 53, 57, 60, 65, 69, 74 }, // F6
            new[] { 55, 57, 62, 67, 69, 74 }, // Gsus2/A
        };

        // Section A (0-3) & full bed Guzheng arpeggios + Guqin bass anchor.
        for (int bar = 0; bar < 16; bar++)
        {
            var ch = arpChords[bar % 4];
            bool isC = bar >= 12;
            bool isA = bar < 4;
            double guzhengGain = isC ? 0.25 : 0.30;
            int stepCount = isC ? 4 : 8;
            double beatStep = isC ? 1.0 : 0.5;

            for (int i = 0; i < stepCount; i++)
            {
                int noteIdx = isC ? (i % 4) : (i < 5 ? i : 8 - i);
                double midi = ch[Math.Clamp(noteIdx, 0, ch.Length - 1)];
                double vel = s.Humanize(isA ? 0.62 : (isC ? 0.52 : 0.58), i / 2);
                double pan = -0.35 + (i / (double)stepCount) * 0.70;
                int pos = s.BarBeatToSample(bar, i * beatStep + s.MicroOffset(0.01));
                PluckedInstruments.RenderGuzheng(buf, pos, midi, s.BeatsToSec(isC ? 3.8 : 2.9), vel, pan, guzhengGain);
            }

            // Guqin bass anchor on bar start (deep silk glide on B section).
            double bassMidi = (bar % 4) switch { 0 => 38, 1 => 36, 2 => 41, _ => 43 };
            double glide = (bar >= 4 && bar < 12 && bar % 2 == 1) ? -2.0 : 0.0;
            PluckedInstruments.RenderGuqin(buf, s.BarBeatToSample(bar, 0.0), bassMidi, s.BeatsToSec(3.8), isC ? 0.58 : 0.72, glide, -0.18, 0.34);

            // Delicate Wind Chimes in Section A and C.
            if (isA || isC)
            {
                double chimeMidi = (bar % 2 == 0) ? 86 : 81;
                Percussion.RenderWindChime(buf, s.BarBeatToSample(bar, bar % 2 == 0 ? 0.0 : 2.5), chimeMidi, isC ? 0.34 : 0.42, bar % 2 == 0 ? 0.48 : -0.42, 0.12);
            }
        }

        // Section B (4-11): Expressive Dizi lead melody over Guqin + Guzheng.
        (int Bar, double Beat, double Beats, double Midi, double Vel)[] dizi =
        {
            (4, 0.0, 1.5, 74, 0.76), (4, 1.5, 0.5, 72, 0.62), (4, 2.0, 2.0, 69, 0.72),
            (5, 0.0, 1.0, 67, 0.66), (5, 1.0, 1.0, 69, 0.68), (5, 2.0, 2.0, 65, 0.70),
            (6, 0.0, 1.5, 67, 0.72), (6, 1.5, 0.5, 69, 0.64), (6, 2.0, 1.0, 72, 0.76), (6, 3.0, 1.0, 74, 0.78),
            (7, 0.0, 3.5, 72, 0.74),
            (8, 0.0, 1.5, 77, 0.80), (8, 1.5, 0.5, 74, 0.68), (8, 2.0, 1.0, 72, 0.72), (8, 3.0, 1.0, 69, 0.68),
            (9, 0.0, 1.5, 72, 0.74), (9, 1.5, 0.5, 69, 0.64), (9, 2.0, 2.0, 67, 0.70),
            (10, 0.0, 1.0, 65, 0.68), (10, 1.0, 1.0, 67, 0.70), (10, 2.0, 2.0, 69, 0.74),
            (11, 0.0, 3.6, 62, 0.68),
        };
        foreach (var n in dizi)
        {
            BowedAndWind.RenderDizi(buf, s.BarBeatToSample(n.Bar, n.Beat), n.Midi, s.BeatsToSec(n.Beats + 0.12), n.Vel, 0.12, 0.25, isXiao: false);
        }

        // Section C (12-15): Calm Xiao echo + open D/A fifth resolving seamlessly into bar 0.
        BowedAndWind.RenderDizi(buf, s.BarBeatToSample(12, 0.5), 69, s.BeatsToSec(2.8), 0.56, -0.15, 0.22, isXiao: true);
        BowedAndWind.RenderDizi(buf, s.BarBeatToSample(14, 0.0), 62, s.BeatsToSec(3.6), 0.52, -0.08, 0.21, isXiao: true);
        PluckedInstruments.RenderGuzheng(buf, s.BarBeatToSample(15, 0.0), 62, s.BeatsToSec(4.0), 0.50, -0.15, 0.24);
        PluckedInstruments.RenderGuzheng(buf, s.BarBeatToSample(15, 1.0), 69, s.BeatsToSec(3.8), 0.46, 0.15, 0.24);
        BowedAndWind.RenderDarkStringsPad(buf, s.BarBeatToSample(0, 0.0), new[] { 50.0, 57.0, 62.0 }, s.BeatsToSec(16.0), 0.42, 760.0, 0.10);
        BowedAndWind.RenderDarkStringsPad(buf, s.BarBeatToSample(4, 0.0), new[] { 50.0, 57.0, 65.0 }, s.BeatsToSec(32.0), 0.48, 880.0, 0.11);
        BowedAndWind.RenderDarkStringsPad(buf, s.BarBeatToSample(12, 0.0), new[] { 50.0, 57.0 }, s.BeatsToSec(16.0), 0.40, 720.0, 0.09);

        return ("bgm_menu", s, 0.34, 0.87, 0.38);
    }

    public static (string Name, SongBuilder Song, double WetMix, double RoomSize, double Damping) BuildDuelCalm()
    {
        // E Minor Pentatonic, 118 BPM, 24 bars (A: 0-7, B: 8-15, C: 16-23)
        var s = new SongBuilder(118.0, 24, 0x2020BUL);
        var buf = s.Buffer;

        int[] bassCycle = { 40, 40, 43, 45, 40, 47, 45, 43 };
        int[][] ostinato =
        {
            new[] { 64, 71, 67, 71, 64, 74, 71, 67 },
            new[] { 67, 74, 71, 74, 67, 76, 74, 71 },
            new[] { 69, 76, 71, 76, 69, 74, 71, 69 },
            new[] { 64, 71, 74, 71, 67, 71, 69, 67 },
        };

        for (int bar = 0; bar < 24; bar++)
        {
            bool isC = bar >= 16;
            bool isB = bar >= 8 && bar < 16;
            var pat = ostinato[bar % 4];
            for (int i = 0; i < 8; i++)
            {
                double vel = s.Humanize(isB ? 0.56 : 0.68, i / 2);
                double pan = (i % 2 == 0) ? -0.28 : 0.28;
                PluckedInstruments.RenderGuzheng(buf, s.BarBeatToSample(bar, i * 0.5), pat[i], s.BeatsToSec(1.3), vel, pan, 0.28);
            }

            // Guqin rhythmic foundation.
            double bass = bassCycle[bar % bassCycle.Length];
            PluckedInstruments.RenderGuqin(buf, s.BarBeatToSample(bar, 0.0), bass, s.BeatsToSec(2.1), 0.78, 0.0, -0.15, 0.32);
            PluckedInstruments.RenderGuqin(buf, s.BarBeatToSample(bar, 2.5), bass + 7, s.BeatsToSec(1.4), 0.58, 0.0, -0.10, 0.24);

            // Tanggu + Woodblock martial groove (denser in C).
            Percussion.RenderTanggu(buf, s.BarBeatToSample(bar, 0.0), s.Humanize(0.88, 0), -0.18, 0.32, 0.96);
            Percussion.RenderWoodblock(buf, s.BarBeatToSample(bar, 1.0), 0.68, 0.32, 0.22, false);
            Percussion.RenderTanggu(buf, s.BarBeatToSample(bar, 2.0), s.Humanize(0.76, 2), -0.12, 0.28, 1.04);
            Percussion.RenderWoodblock(buf, s.BarBeatToSample(bar, 3.0), 0.72, 0.34, 0.22, true);
            Percussion.RenderWoodblock(buf, s.BarBeatToSample(bar, 3.5), 0.55, 0.30, 0.18, false);

            if (isC)
            {
                Percussion.RenderTaiko(buf, s.BarBeatToSample(bar, 0.0), bar % 2 == 0 ? 0.85 : 0.62, 0.0, 0.36);
                Percussion.RenderTanggu(buf, s.BarBeatToSample(bar, 1.5), 0.64, -0.22, 0.25, 1.08);
                Percussion.RenderTanggu(buf, s.BarBeatToSample(bar, 2.5), 0.70, 0.18, 0.26, 0.94);
                if (bar == 23)
                {
                    for (int k = 0; k < 4; k++)
                        Percussion.RenderTanggu(buf, s.BarBeatToSample(bar, 2.0 + k * 0.5), 0.68 + k * 0.08, -0.1 + k * 0.1, 0.30, 1.0 + k * 0.06);
                }
            }
            else if (bar % 4 == 0)
            {
                Percussion.RenderTaiko(buf, s.BarBeatToSample(bar, 0.0), 0.72, 0.0, 0.32);
            }
        }

        // Section B (8-15): Dizi & Erhu call-and-response duel.
        double prevErhu = 64;
        (int Bar, double Beat, double Beats, double Midi, bool Erhu)[] dialog =
        {
            (8, 0.0, 1.0, 76, false), (8, 1.0, 0.5, 74, false), (8, 1.5, 0.5, 71, false), (8, 2.0, 1.8, 74, false),
            (10, 0.0, 1.0, 67, true), (10, 1.0, 0.5, 69, true), (10, 1.5, 0.5, 71, true), (10, 2.0, 1.8, 76, true),
            (12, 0.0, 1.0, 79, false), (12, 1.0, 0.5, 76, false), (12, 1.5, 0.5, 74, false), (12, 2.0, 1.8, 71, false),
            (14, 0.0, 1.0, 74, true), (14, 1.0, 1.0, 71, true), (14, 2.0, 1.0, 69, true), (14, 3.0, 1.0, 71, true),
        };
        foreach (var d in dialog)
        {
            if (d.Erhu)
            {
                BowedAndWind.RenderErhu(buf, s.BarBeatToSample(d.Bar, d.Beat), d.Midi, prevErhu, s.BeatsToSec(d.Beats + 0.08), 0.80, -0.22, 0.25);
                prevErhu = d.Midi;
            }
            else
            {
                BowedAndWind.RenderDizi(buf, s.BarBeatToSample(d.Bar, d.Beat), d.Midi, s.BeatsToSec(d.Beats + 0.08), 0.78, 0.22, 0.25);
            }
        }

        // Section C (16-23): Harmony climax (Dizi high + Erhu counterpoint).
        (int Bar, double Beat, double Beats, double Midi)[] cLead =
        {
            (16, 0.0, 1.0, 76), (16, 1.0, 1.0, 79), (16, 2.0, 1.0, 81), (16, 3.0, 1.0, 79),
            (17, 0.0, 1.5, 76), (17, 1.5, 0.5, 74), (17, 2.0, 2.0, 71),
            (18, 0.0, 1.0, 74), (18, 1.0, 1.0, 76), (18, 2.0, 2.0, 79),
            (19, 0.0, 3.5, 83),
            (20, 0.0, 1.0, 81), (20, 1.0, 1.0, 79), (20, 2.0, 1.0, 76), (20, 3.0, 1.0, 74),
            (21, 0.0, 1.5, 76), (21, 1.5, 0.5, 74), (21, 2.0, 2.0, 71),
            (22, 0.0, 1.0, 69), (22, 1.0, 1.0, 71), (22, 2.0, 1.0, 74), (22, 3.0, 1.0, 76),
            (23, 0.0, 3.6, 76),
        };
        foreach (var n in cLead)
        {
            BowedAndWind.RenderDizi(buf, s.BarBeatToSample(n.Bar, n.Beat), n.Midi, s.BeatsToSec(n.Beats + 0.06), 0.78, 0.24, 0.23);
            BowedAndWind.RenderErhu(buf, s.BarBeatToSample(n.Bar, n.Beat), n.Midi - 12, prevErhu, s.BeatsToSec(n.Beats + 0.06), 0.72, -0.24, 0.20);
            prevErhu = n.Midi - 12;
        }
        Percussion.RenderBronzeGong(buf, s.BarBeatToSample(16, 0.0), 0.55, 128.0, 3.2, 0.0, 0.16);

        return ("bgm_duel_calm", s, 0.20, 0.78, 0.44);
    }

    public static (string Name, SongBuilder Song, double WetMix, double RoomSize, double Damping) BuildDuelFierce()
    {
        // A Minor Pentatonic + b5 (A, C, D, Eb, E, G), 146 BPM, 32 bars
        var s = new SongBuilder(146.0, 32, 0x3030CUL);
        var buf = s.Buffer;
        int step16 = s.SamplesPerBeat / 4;

        int[] pipaRoots = { 69, 69, 72, 74, 75, 76, 72, 69 }; // A, A, C, D, Eb, E, C, A

        for (int bar = 0; bar < 32; bar++)
        {
            int root = pipaRoots[bar % pipaRoots.Length];
            bool highEnergy = bar >= 16;

            // Pipa 1/16 tremolo ostinato driving the storm tempo.
            PluckedInstruments.RenderPipaTremolo(buf, s.BarBeatToSample(bar, 0.0), root, 8, step16, 0.66, -0.30, 0.22);
            PluckedInstruments.RenderPipaTremolo(buf, s.BarBeatToSample(bar, 2.0), bar % 2 == 0 ? root - 5 : root + 3, 8, step16, 0.62, 0.30, 0.21);

            // Guzheng interlocking accent runs in section C & D.
            if (highEnergy)
            {
                for (int i = 0; i < 4; i++)
                {
                    int gNote = root - 12 + (i % 2 == 0 ? 0 : 7);
                    PluckedInstruments.RenderGuzheng(buf, s.BarBeatToSample(bar, i + 0.5), gNote, s.BeatsToSec(0.95), 0.58, i % 2 == 0 ? 0.36 : -0.36, 0.22);
                }
            }

            // Taiko war drums + Tanggu + Woodblock.
            Percussion.RenderTaiko(buf, s.BarBeatToSample(bar, 0.0), s.Humanize(0.96, 0), -0.08, 0.48);
            Percussion.RenderTaiko(buf, s.BarBeatToSample(bar, 1.5), 0.72, 0.08, 0.38);
            Percussion.RenderTaiko(buf, s.BarBeatToSample(bar, 2.0), s.Humanize(0.88, 2), -0.05, 0.44);
            Percussion.RenderTanggu(buf, s.BarBeatToSample(bar, 1.0), 0.78, -0.25, 0.28, 1.0);
            Percussion.RenderTanggu(buf, s.BarBeatToSample(bar, 3.0), 0.84, 0.22, 0.30, 1.06);
            Percussion.RenderWoodblock(buf, s.BarBeatToSample(bar, 2.5), 0.60, 0.35, 0.18, true);

            if (bar % 8 == 0)
            {
                Percussion.RenderBronzeGong(buf, s.BarBeatToSample(bar, 0.0), bar == 24 ? 0.88 : 0.74, 110.0, 3.4, 0.0, 0.22);
            }
            if (bar == 31)
            {
                for (int k = 0; k < 8; k++)
                    Percussion.RenderTaiko(buf, s.BarBeatToSample(bar, k * 0.5), 0.60 + k * 0.05, (k % 2 == 0 ? -0.15 : 0.15), 0.36);
            }

            // Low Guqin bass anchor.
            PluckedInstruments.RenderGuqin(buf, s.BarBeatToSample(bar, 0.0), root - 24, s.BeatsToSec(2.0), 0.78, 0.0, -0.10, 0.30);
        }

        // Dramatic Erhu lead leaning on b5 (Eb -> D / E) in B (8-15), C (16-23), D (24-31).
        double prev = 69;
        (int Bar, double Beat, double Beats, double Midi)[] erhu =
        {
            (8, 0.0, 1.5, 69), (8, 1.5, 0.5, 72), (8, 2.0, 1.0, 74), (8, 3.0, 1.0, 75),
            (9, 0.0, 2.0, 76), (9, 2.0, 1.0, 75), (9, 3.0, 1.0, 74),
            (10, 0.0, 1.5, 72), (10, 1.5, 0.5, 74), (10, 2.0, 2.0, 69),
            (11, 0.0, 1.5, 75), (11, 1.5, 1.0, 74), (11, 2.5, 1.5, 72),
            (12, 0.0, 1.0, 76), (12, 1.0, 1.0, 79), (12, 2.0, 1.0, 81), (12, 3.0, 1.0, 79),
            (13, 0.0, 1.5, 75), (13, 1.5, 0.5, 76), (13, 2.0, 2.0, 74),
            (14, 0.0, 1.0, 72), (14, 1.0, 1.0, 74), (14, 2.0, 1.0, 75), (14, 3.0, 1.0, 76),
            (15, 0.0, 3.6, 81),
            // Section C/D rising intensity
            (20, 0.0, 1.0, 81), (20, 1.0, 0.5, 79), (20, 1.5, 0.5, 76), (20, 2.0, 2.0, 75),
            (21, 0.0, 1.0, 76), (21, 1.0, 1.0, 74), (21, 2.0, 2.0, 72),
            (24, 0.0, 1.0, 81), (24, 1.0, 1.0, 84), (24, 2.0, 1.0, 81), (24, 3.0, 1.0, 79),
            (25, 0.0, 2.0, 75), (25, 2.0, 2.0, 76),
            (26, 0.0, 1.0, 79), (26, 1.0, 1.0, 81), (26, 2.0, 2.0, 84),
            (27, 0.0, 3.6, 81),
            (28, 0.0, 1.0, 76), (28, 1.0, 1.0, 75), (28, 2.0, 1.0, 74), (28, 3.0, 1.0, 72),
            (29, 0.0, 1.5, 74), (29, 1.5, 0.5, 75), (29, 2.0, 2.0, 76),
            (30, 0.0, 1.0, 79), (30, 1.0, 1.0, 76), (30, 2.0, 1.0, 75), (30, 3.0, 1.0, 74),
            (31, 0.0, 3.6, 69),
        };
        foreach (var n in erhu)
        {
            BowedAndWind.RenderErhu(buf, s.BarBeatToSample(n.Bar, n.Beat), n.Midi, prev, s.BeatsToSec(n.Beats + 0.06), 0.86, 0.08, 0.27);
            prev = n.Midi;
        }

        // Subtle dark low fifth bed for storm weight.
        BowedAndWind.RenderDarkStringsPad(buf, s.BarBeatToSample(16, 0.0), new[] { 45.0, 52.0, 57.0 }, s.BeatsToSec(64.0), 0.50, 860.0, 0.11);

        return ("bgm_duel_fierce", s, 0.21, 0.80, 0.42);
    }
}
