using Godot;

namespace GameClient.Audio;

/// <summary>
/// Lazy procedural fallback synthesizer for 3 seamless 8-second Xianxia pentatonic BGM loops
/// and all 19 combat/UI SFX. Generated only when real .ogg/.wav files are absent on disk.
/// </summary>
public static class ProceduralAudioSynth
{
    private const int SampleRate = 22050;

    public static AudioStreamWav? CreateBgmLoop(string trackName) => trackName switch
    {
        "bgm_menu" => BuildBgmLoop(mode: 0),
        "bgm_duel_calm" => BuildBgmLoop(mode: 0),
        "bgm_duel_fierce" => BuildBgmLoop(mode: 1),
        "bgm_battle" => BuildBgmLoop(mode: 1),
        "bgm_boss_p1" => BuildBgmLoop(mode: 1),
        "bgm_boss_p2" => BuildBgmLoop(mode: 2),
        _ => null
    };

    public static AudioStreamWav? CreateSfx(string name) => name switch
    {
        "ui_move" => BuildToneSfx(0.055f, 880f, 1020f, 0.28f, noiseAmt: 0.0f),
        "ui_confirm" => BuildChordSfx(0.14f, 587.33f, 880f, 0.34f),
        "ui_cancel" => BuildToneSfx(0.12f, 440f, 293.66f, 0.28f, noiseAmt: 0.0f),
        "round_gong" => BuildGongSfx(0.95f, 146.83f, 0.55f),
        "boss_phase2" => BuildGongSfx(0.85f, 98.0f, 0.62f, rumble: true),
        "ko_impact" => BuildImpactSfx(0.60f, 130f, 38f, 0.65f, metallic: 0.25f),
        "sword_swing_light" => BuildWhooshSfx(0.11f, 0.35f, highCut: 0.45f),
        "sword_swing_mid" => BuildWhooshSfx(0.15f, 0.42f, highCut: 0.38f),
        "sword_swing_heavy" => BuildWhooshSfx(0.21f, 0.50f, highCut: 0.28f),
        "hit_impact" => BuildImpactSfx(0.11f, 190f, 65f, 0.52f, metallic: 0.08f),
        "block_thud" => BuildImpactSfx(0.09f, 260f, 110f, 0.40f, metallic: 0.35f),
        "parry_clang" => BuildChordSfx(0.28f, 1320f, 1980f, 0.52f, ringNoise: 0.22f),
        "clash_ring" => BuildChordSfx(0.32f, 1180f, 1770f, 0.56f, ringNoise: 0.28f),
        "guard_break" => BuildImpactSfx(0.36f, 240f, 48f, 0.60f, metallic: 0.40f),
        "sword_wave_cast" => BuildToneSfx(0.24f, 620f, 1480f, 0.40f, noiseAmt: 0.22f),
        "sword_wave_hit" => BuildImpactSfx(0.18f, 320f, 80f, 0.48f, metallic: 0.18f),
        "sword_dash_through" => BuildWhooshSfx(0.19f, 0.48f, highCut: 0.50f),
        "pillar_impact" => BuildImpactSfx(0.42f, 155f, 42f, 0.64f, metallic: 0.32f),
        "ult_cast_voice" => BuildGongSfx(0.65f, 220.0f, 0.52f, rumble: true),
        _ => null
    };

    private static AudioStreamWav BuildBgmLoop(int mode)
    {
        const float duration = 8.0f;
        int totalSamples = (int)(SampleRate * duration);
        var buf = new float[totalSamples];

        // D minor pentatonic frequencies: D, F, G, A, C
        double[] melody = mode switch
        {
            0 => new[] { 293.66, 349.23, 392.00, 440.00, 523.25, 440.00, 392.00, 349.23 }, // Calm menu
            1 => new[] { 293.66, 440.00, 392.00, 523.25, 587.33, 440.00, 392.00, 349.23 }, // Battle
            _ => new[] { 220.00, 261.63, 293.66, 329.63, 220.00, 246.94, 311.13, 220.00 }  // Boss P2 tense
        };
        double droneFreq = mode == 2 ? 55.0 : (mode == 1 ? 73.42 : 73.42);
        double beatDur = mode == 2 ? 0.25 : (mode == 1 ? 0.5 : 1.0);
        double noteDur = mode == 2 ? 0.5 : 1.0;

        uint rng = 0x13572468u + (uint)mode * 97u;
        for (int i = 0; i < totalSamples; i++)
        {
            double t = (double)i / SampleRate;
            double sample = 0.0;

            // Soft low atmospheric drone (exact integer cycles inside 8s loop -> zero click)
            double qDrone = System.Math.Round(droneFreq * duration) / duration;
            sample += System.Math.Sin(System.Math.Tau * qDrone * t) * (mode == 2 ? 0.14 : 0.09);
            sample += System.Math.Sin(System.Math.Tau * qDrone * 1.5 * t) * (mode == 2 ? 0.07 : 0.04);

            // Pentatonic plucked motif
            int noteIdx = (int)(t / noteDur) % melody.Length;
            double localT = t % noteDur;
            double qNote = System.Math.Round(melody[noteIdx] * duration) / duration;
            double env = System.Math.Exp(-localT * (mode == 0 ? 3.2 : 5.5)) * System.Math.Min(1.0, localT * 120.0);
            double pluck = System.Math.Sin(System.Math.Tau * qNote * t) + 0.35 * System.Math.Sin(System.Math.Tau * qNote * 2.0 * t);
            sample += pluck * env * (mode == 0 ? 0.14 : 0.16);

            // Martial percussion pulse for battle & boss phase 2
            if (mode >= 1)
            {
                double bT = t % beatDur;
                double bEnv = System.Math.Exp(-bT * (mode == 2 ? 18.0 : 12.0));
                rng = rng * 1664525u + 1013904223u;
                double n = ((rng & 0xFFFF) / 32768.0) - 1.0;
                double kickFreq = mode == 2 ? 68.0 : 58.0;
                double drum = System.Math.Sin(System.Math.Tau * kickFreq * bT * (1.0 + 0.5 * bEnv)) + n * 0.15;
                sample += drum * bEnv * (mode == 2 ? 0.18 : 0.12);
            }

            // Tiny cross-boundary envelope to guarantee exact zero-crossing seam
            double seam = 1.0;
            int fadeSamples = 128;
            if (i < fadeSamples) seam = (double)i / fadeSamples;
            else if (i >= totalSamples - fadeSamples) seam = (double)(totalSamples - 1 - i) / fadeSamples;

            buf[i] = (float)(sample * seam);
        }

        return ToWav(buf, loop: true);
    }

    private static AudioStreamWav BuildToneSfx(float dur, float f0, float f1, float amp, float noiseAmt)
    {
        int count = (int)(SampleRate * dur);
        var buf = new float[count];
        double phase = 0.0;
        uint rng = 0x2468ACE1u;
        for (int i = 0; i < count; i++)
        {
            double u = (double)i / count;
            double f = f0 + (f1 - f0) * u;
            phase += System.Math.Tau * f / SampleRate;
            rng = rng * 1664525u + 1013904223u;
            double n = ((rng & 0xFFFF) / 32768.0) - 1.0;
            double env = System.Math.Sin(u * System.Math.PI);
            buf[i] = (float)((System.Math.Sin(phase) * (1.0 - noiseAmt) + n * noiseAmt) * env * amp);
        }
        return ToWav(buf, loop: false);
    }

    private static AudioStreamWav BuildWhooshSfx(float dur, float amp, float highCut)
    {
        int count = (int)(SampleRate * dur);
        var buf = new float[count];
        uint rng = 0x89ABCDEFu;
        double lp = 0.0;
        for (int i = 0; i < count; i++)
        {
            double u = (double)i / count;
            rng = rng * 1664525u + 1013904223u;
            double n = ((rng & 0xFFFF) / 32768.0) - 1.0;
            double alpha = highCut * (0.35 + 0.65 * System.Math.Sin(u * System.Math.PI));
            lp += (n - lp) * alpha;
            double env = System.Math.Pow(System.Math.Sin(u * System.Math.PI), 0.7);
            buf[i] = (float)(lp * env * amp * 1.6);
        }
        return ToWav(buf, loop: false);
    }

    private static AudioStreamWav BuildImpactSfx(float dur, float f0, float f1, float amp, float metallic)
    {
        int count = (int)(SampleRate * dur);
        var buf = new float[count];
        double phase = 0.0;
        uint rng = 0xCAFEBABEu;
        for (int i = 0; i < count; i++)
        {
            double u = (double)i / count;
            double f = f0 * System.Math.Pow(f1 / f0, u);
            phase += System.Math.Tau * f / SampleRate;
            rng = rng * 1664525u + 1013904223u;
            double n = ((rng & 0xFFFF) / 32768.0) - 1.0;
            double env = System.Math.Exp(-u * 6.5);
            double metal = metallic * System.Math.Sin(System.Math.Tau * (f0 * 4.7) * (double)i / SampleRate) * System.Math.Exp(-u * 12.0);
            buf[i] = (float)((System.Math.Sin(phase) * 0.75 + n * 0.35 * System.Math.Exp(-u * 16.0) + metal) * env * amp);
        }
        return ToWav(buf, loop: false);
    }

    private static AudioStreamWav BuildChordSfx(float dur, float f1, float f2, float amp, float ringNoise = 0f)
    {
        int count = (int)(SampleRate * dur);
        var buf = new float[count];
        uint rng = 0x55AA1234u;
        for (int i = 0; i < count; i++)
        {
            double t = (double)i / SampleRate;
            double u = (double)i / count;
            double env = System.Math.Exp(-u * 5.2) * System.Math.Min(1.0, i / 40.0);
            rng = rng * 1664525u + 1013904223u;
            double n = ((rng & 0xFFFF) / 32768.0) - 1.0;
            double s = 0.55 * System.Math.Sin(System.Math.Tau * f1 * t) + 0.45 * System.Math.Sin(System.Math.Tau * f2 * t);
            s += ringNoise * n * System.Math.Exp(-u * 22.0);
            buf[i] = (float)(s * env * amp);
        }
        return ToWav(buf, loop: false);
    }

    private static AudioStreamWav BuildGongSfx(float dur, float baseFreq, float amp, bool rumble = false)
    {
        int count = (int)(SampleRate * dur);
        var buf = new float[count];
        for (int i = 0; i < count; i++)
        {
            double t = (double)i / SampleRate;
            double u = (double)i / count;
            double env = System.Math.Exp(-u * 2.8) * System.Math.Min(1.0, i / 120.0);
            double s = System.Math.Sin(System.Math.Tau * baseFreq * t) * 0.55
                + System.Math.Sin(System.Math.Tau * baseFreq * 2.02 * t) * 0.28
                + System.Math.Sin(System.Math.Tau * baseFreq * 3.17 * t) * 0.17;
            if (rumble) s += System.Math.Sin(System.Math.Tau * (baseFreq * 0.5) * t) * 0.35;
            buf[i] = (float)(s * env * amp);
        }
        return ToWav(buf, loop: false);
    }

    private static AudioStreamWav ToWav(float[] samples, bool loop)
    {
        var pcm = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            int v = (int)System.Math.Round(System.Math.Clamp(samples[i], -0.98f, 0.98f) * 32767.0);
            short s = (short)v;
            pcm[i * 2] = (byte)(s & 0xFF);
            pcm[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }

        var wav = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = SampleRate,
            Stereo = false,
            Data = pcm
        };
        if (loop)
        {
            wav.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
            wav.LoopBegin = 0;
            wav.LoopEnd = samples.Length;
        }
        return wav;
    }
}
