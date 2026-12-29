namespace BgmForge.Dsp;

/// <summary>
/// Simple biquad filter for woody Erhu formants, flute breath noise, and warm string lowpass.
/// </summary>
public struct Biquad
{
    private double _b0, _b1, _b2, _a1, _a2;
    private double _z1, _z2;

    public static Biquad BandPass(double freq, double q)
    {
        double w0 = 2.0 * Math.PI * Math.Clamp(freq, 40.0, StereoBuffer.SampleRate * 0.45) / StereoBuffer.SampleRate;
        double alpha = Math.Sin(w0) / (2.0 * q);
        double a0 = 1.0 + alpha;
        return new Biquad
        {
            _b0 = alpha / a0,
            _b1 = 0.0,
            _b2 = -alpha / a0,
            _a1 = (-2.0 * Math.Cos(w0)) / a0,
            _a2 = (1.0 - alpha) / a0
        };
    }

    public static Biquad LowPass(double freq, double q = 0.707)
    {
        double w0 = 2.0 * Math.PI * Math.Clamp(freq, 40.0, StereoBuffer.SampleRate * 0.45) / StereoBuffer.SampleRate;
        double cosW = Math.Cos(w0);
        double alpha = Math.Sin(w0) / (2.0 * q);
        double a0 = 1.0 + alpha;
        return new Biquad
        {
            _b0 = (1.0 - cosW) * 0.5 / a0,
            _b1 = (1.0 - cosW) / a0,
            _b2 = (1.0 - cosW) * 0.5 / a0,
            _a1 = (-2.0 * cosW) / a0,
            _a2 = (1.0 - alpha) / a0
        };
    }

    public double Process(double x)
    {
        double y = _b0 * x + _z1;
        _z1 = _b1 * x - _a1 * y + _z2;
        _z2 = _b2 * x - _a2 * y;
        return y;
    }
}

/// <summary>
/// Expressive bowed/wind instruments (Erhu, Dizi/Xiao) and dark Boss string pad.
/// </summary>
public static class BowedAndWind
{
    public static void RenderErhu(
        StereoBuffer buf,
        int startSample,
        double midi,
        double prevMidi,
        double durationSec,
        double velocity,
        double pan = 0.0,
        double gain = 0.28)
    {
        int total = (int)(durationSec * StereoBuffer.SampleRate);
        if (total <= 0) return;

        var f1 = Biquad.BandPass(900.0, 2.2);
        var f2 = Biquad.BandPass(2400.0, 3.0);
        var rosinBp = Biquad.BandPass(3100.0, 1.4);
        var softLp = Biquad.LowPass(4200.0, 0.707);

        double phase = 0.0;
        double vibPhase = 0.0;
        double glideSamples = Math.Min(total * 0.35, 0.068 * StereoBuffer.SampleRate);
        double attackSamples = Math.Min(total * 0.28, 0.075 * StereoBuffer.SampleRate);
        double releaseSamples = Math.Min(total * 0.30, 0.095 * StereoBuffer.SampleRate);
        double amp = Math.Clamp(velocity, 0.05, 1.2) * gain;

        for (int n = 0; n < total; n++)
        {
            double t = (double)n / StereoBuffer.SampleRate;
            double g = glideSamples > 1.0 ? Math.Clamp(n / glideSamples, 0.0, 1.0) : 1.0;
            g = g * g * (3.0 - 2.0 * g);

            // Delayed natural vibrato (~5.2 Hz) ramping in after ~140ms.
            double vibDepth = Math.Clamp((t - 0.14) / 0.22, 0.0, 1.0) * 0.26;
            double vibrato = Math.Sin(vibPhase) * vibDepth;
            vibPhase += (2.0 * Math.PI * 5.2) / StereoBuffer.SampleRate;

            double curMidi = prevMidi + (midi - prevMidi) * g + vibrato;
            double freq = StereoBuffer.MidiToFreq(curMidi);
            phase += freq / StereoBuffer.SampleRate;
            if (phase >= 1.0) phase -= 1.0;

            // Band-limited bowed string blend (warm saw + subtle odd resonance).
            double saw = 2.0 * phase - 1.0;
            double tri = 2.0 * Math.Abs(2.0 * phase - 1.0) - 1.0;
            double raw = saw * 0.62 + tri * 0.25 + Math.Sin(2.0 * Math.PI * phase) * 0.13;
            double rosin = rosinBp.Process(buf.Rng.NextBipolar()) * 0.055;

            double body = raw * 0.34 + f1.Process(raw) * 1.15 + f2.Process(raw) * 0.72 + rosin;
            double tone = softLp.Process(body);

            double env = 1.0;
            if (n < attackSamples) env = Math.Sin((Math.PI * 0.5) * (n / attackSamples));
            else if (n > total - releaseSamples) env = Math.Sin((Math.PI * 0.5) * ((total - n) / releaseSamples));

            buf.AddMono(startSample + n, tone * env, pan, amp);
        }
    }

    public static void RenderDizi(
        StereoBuffer buf,
        int startSample,
        double midi,
        double durationSec,
        double velocity,
        double pan = 0.0,
        double gain = 0.26,
        bool isXiao = false)
    {
        int total = (int)(durationSec * StereoBuffer.SampleRate);
        if (total <= 0) return;

        var breathBp = Biquad.BandPass(isXiao ? 1800.0 : 2600.0, 1.8);
        double phase = 0.0;
        double vibPhase = 0.0;
        double attackSamples = Math.Min(total * 0.25, (isXiao ? 0.105 : 0.055) * StereoBuffer.SampleRate);
        double releaseSamples = Math.Min(total * 0.28, 0.095 * StereoBuffer.SampleRate);
        double amp = Math.Clamp(velocity, 0.05, 1.2) * gain;

        for (int n = 0; n < total; n++)
        {
            double t = (double)n / StereoBuffer.SampleRate;
            double vibDepth = Math.Clamp((t - 0.16) / 0.26, 0.0, 1.0) * (isXiao ? 0.14 : 0.19);
            double curMidi = midi + Math.Sin(vibPhase) * vibDepth;
            vibPhase += (2.0 * Math.PI * (isXiao ? 4.3 : 4.8)) / StereoBuffer.SampleRate;

            double freq = StereoBuffer.MidiToFreq(curMidi);
            phase += (2.0 * Math.PI * freq) / StereoBuffer.SampleRate;

            double h2 = isXiao ? 0.14 : 0.24;
            double h3 = isXiao ? 0.04 : 0.085;
            double flute = Math.Sin(phase) + Math.Sin(phase * 2.0) * h2 + Math.Sin(phase * 3.0) * h3;

            double breathEnv = Math.Exp(-t * 14.0) * 0.34 + 0.055;
            double breath = breathBp.Process(buf.Rng.NextBipolar()) * breathEnv;

            double env = 1.0;
            if (n < attackSamples) env = Math.Sin((Math.PI * 0.5) * (n / attackSamples));
            else if (n > total - releaseSamples) env = Math.Sin((Math.PI * 0.5) * ((total - n) / releaseSamples));

            buf.AddMono(startSample + n, (flute * 0.72 + breath) * env, pan, amp);
        }
    }

    public static void RenderDarkStringsPad(
        StereoBuffer buf,
        int startSample,
        double[] chordMidis,
        double durationSec,
        double velocity,
        double cutoffHz = 980.0,
        double gain = 0.19)
    {
        int total = (int)(durationSec * StereoBuffer.SampleRate);
        if (total <= 0 || chordMidis.Length == 0) return;

        int voiceCount = chordMidis.Length * 3;
        double[] phases = new double[voiceCount];
        double[] freqs = new double[voiceCount];
        double[] detunes = { -0.09, 0.0, 0.09 };

        int vi = 0;
        foreach (double m in chordMidis)
        {
            foreach (double d in detunes)
            {
                freqs[vi] = StereoBuffer.MidiToFreq(m + d);
                phases[vi] = buf.Rng.NextDouble();
                vi++;
            }
        }

        var lpL = Biquad.LowPass(cutoffHz, 0.75);
        var lpR = Biquad.LowPass(cutoffHz * 1.03, 0.75);
        double atk = Math.Min(total * 0.25, 0.30 * StereoBuffer.SampleRate);
        double rel = Math.Min(total * 0.30, 0.42 * StereoBuffer.SampleRate);
        double inv = 1.0 / voiceCount;
        double amp = Math.Clamp(velocity, 0.05, 1.2) * gain;

        for (int n = 0; n < total; n++)
        {
            double sumL = 0.0;
            double sumR = 0.0;
            for (int i = 0; i < voiceCount; i++)
            {
                phases[i] += freqs[i] / StereoBuffer.SampleRate;
                if (phases[i] >= 1.0) phases[i] -= 1.0;
                double s = (2.0 * phases[i] - 1.0) * 0.65 + (2.0 * Math.Abs(2.0 * phases[i] - 1.0) - 1.0) * 0.35;
                if (i % 3 == 0) sumL += s * 1.2;
                else if (i % 3 == 2) sumR += s * 1.2;
                else { sumL += s * 0.75; sumR += s * 0.75; }
            }

            double env = 1.0;
            if (n < atk) env = Math.Sin((Math.PI * 0.5) * (n / atk));
            else if (n > total - rel) env = Math.Sin((Math.PI * 0.5) * ((total - n) / rel));

            double oL = lpL.Process(sumL * inv) * env;
            double oR = lpR.Process(sumR * inv) * env;
            buf.AddStereo(startSample + n, oL, oR, amp);
        }
    }
}
