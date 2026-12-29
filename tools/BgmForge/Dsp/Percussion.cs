namespace BgmForge.Dsp;

/// <summary>
/// Eastern orchestral percussion: Taiko war drum, double-kick, Tanggu, Woodblock, FM Bronze Gong, and Wind Chime.
/// </summary>
public static class Percussion
{
    public static void RenderTaiko(
        StereoBuffer buf,
        int startSample,
        double velocity = 1.0,
        double pan = 0.0,
        double gain = 0.52,
        double startHz = 142.0,
        double endHz = 48.0)
    {
        int total = (int)(0.78 * StereoBuffer.SampleRate);
        var malletLp = Biquad.LowPass(620.0, 0.8);
        double phase = 0.0;
        double amp = Math.Clamp(velocity, 0.05, 1.3) * gain;

        for (int n = 0; n < total; n++)
        {
            double t = (double)n / StereoBuffer.SampleRate;
            double freq = endHz + (startHz - endHz) * Math.Exp(-t * 16.5);
            phase += (2.0 * Math.PI * freq) / StereoBuffer.SampleRate;

            double body = Math.Sin(phase) * Math.Exp(-t * 4.9);
            double sub = Math.Sin(phase * 0.5) * Math.Exp(-t * 6.5) * 0.25;
            double transient = malletLp.Process(buf.Rng.NextBipolar()) * Math.Exp(-t * 58.0) * 0.95;
            double sample = Math.Tanh((body + sub + transient) * 1.15);

            buf.AddMono(startSample + n, sample, pan, amp);
        }
    }

    public static void RenderKick(
        StereoBuffer buf,
        int startSample,
        double velocity = 1.0,
        double pan = 0.0,
        double gain = 0.44)
    {
        int total = (int)(0.26 * StereoBuffer.SampleRate);
        double phase = 0.0;
        double amp = Math.Clamp(velocity, 0.05, 1.3) * gain;

        for (int n = 0; n < total; n++)
        {
            double t = (double)n / StereoBuffer.SampleRate;
            double freq = 42.0 + 76.0 * Math.Exp(-t * 28.0);
            phase += (2.0 * Math.PI * freq) / StereoBuffer.SampleRate;

            double body = Math.Sin(phase) * Math.Exp(-t * 12.5);
            double click = buf.Rng.NextBipolar() * Math.Exp(-t * 180.0) * 0.24;
            buf.AddMono(startSample + n, Math.Tanh((body + click) * 1.2), pan, amp);
        }
    }

    public static void RenderTanggu(
        StereoBuffer buf,
        int startSample,
        double velocity = 0.85,
        double pan = -0.18,
        double gain = 0.34,
        double pitchMult = 1.0)
    {
        int total = (int)(0.30 * StereoBuffer.SampleRate);
        var skinBp = Biquad.BandPass(1100.0 * pitchMult, 1.4);
        double phase = 0.0;
        double amp = Math.Clamp(velocity, 0.05, 1.3) * gain;

        for (int n = 0; n < total; n++)
        {
            double t = (double)n / StereoBuffer.SampleRate;
            double freq = (135.0 + 98.0 * Math.Exp(-t * 26.0)) * pitchMult;
            phase += (2.0 * Math.PI * freq) / StereoBuffer.SampleRate;

            double body = Math.Sin(phase) * Math.Exp(-t * 12.0);
            double snap = skinBp.Process(buf.Rng.NextBipolar()) * Math.Exp(-t * 68.0) * 0.65;
            buf.AddMono(startSample + n, body + snap, pan, amp);
        }
    }

    public static void RenderWoodblock(
        StereoBuffer buf,
        int startSample,
        double velocity = 0.7,
        double pan = 0.32,
        double gain = 0.22,
        bool highPitch = false)
    {
        int total = (int)(0.09 * StereoBuffer.SampleRate);
        double f1 = highPitch ? 1040.0 : 840.0;
        double f2 = highPitch ? 1560.0 : 1280.0;
        double amp = Math.Clamp(velocity, 0.05, 1.2) * gain;

        for (int n = 0; n < total; n++)
        {
            double t = (double)n / StereoBuffer.SampleRate;
            double s = Math.Sin(2.0 * Math.PI * f1 * t) * Math.Exp(-t * 58.0) * 0.70
                     + Math.Sin(2.0 * Math.PI * f2 * t) * Math.Exp(-t * 82.0) * 0.42;
            buf.AddMono(startSample + n, s, pan, amp);
        }
    }

    public static void RenderBronzeGong(
        StereoBuffer buf,
        int startSample,
        double velocity = 0.9,
        double baseFreq = 112.0,
        double durationSec = 3.6,
        double pan = 0.0,
        double gain = 0.26)
    {
        int total = (int)(durationSec * StereoBuffer.SampleRate);
        double[] ratios = { 1.0, 1.41, 2.27, 3.18, 4.11 };
        double[] weights = { 0.42, 0.30, 0.22, 0.14, 0.10 };
        var shimmerBp = Biquad.BandPass(3400.0, 0.8);
        double amp = Math.Clamp(velocity, 0.05, 1.2) * gain;

        for (int n = 0; n < total; n++)
        {
            double t = (double)n / StereoBuffer.SampleRate;
            double sum = 0.0;
            for (int i = 0; i < ratios.Length; i++)
            {
                double f = baseFreq * ratios[i];
                double mod = Math.Sin(2.0 * Math.PI * f * 1.47 * t) * 1.2 * Math.Exp(-t * (1.5 + i * 0.45));
                sum += Math.Sin(2.0 * Math.PI * f * t + mod) * weights[i] * Math.Exp(-t * (0.68 + i * 0.36));
            }
            double shimmer = shimmerBp.Process(buf.Rng.NextBipolar()) * Math.Exp(-t * 1.25) * 0.28;
            double atk = Math.Min(1.0, n / (0.012 * StereoBuffer.SampleRate));
            double fade = n > total - 4400 ? (double)(total - n) / 4400.0 : 1.0;

            buf.AddMono(startSample + n, (sum + shimmer) * atk * fade, pan, amp);
        }
    }

    public static void RenderWindChime(
        StereoBuffer buf,
        int startSample,
        double midi,
        double velocity = 0.45,
        double pan = 0.35,
        double gain = 0.13)
    {
        int total = (int)(1.9 * StereoBuffer.SampleRate);
        double f = StereoBuffer.MidiToFreq(midi);
        double amp = Math.Clamp(velocity, 0.05, 1.1) * gain;

        for (int n = 0; n < total; n++)
        {
            double t = (double)n / StereoBuffer.SampleRate;
            double s = Math.Sin(2.0 * Math.PI * f * t) * Math.Exp(-t * 2.2) * 0.72
                     + Math.Sin(2.0 * Math.PI * f * 2.756 * t) * Math.Exp(-t * 4.5) * 0.22
                     + Math.Sin(2.0 * Math.PI * f * 5.12 * t) * Math.Exp(-t * 7.8) * 0.09;
            double atk = Math.Min(1.0, n / 120.0);
            buf.AddMono(startSample + n, s * atk, pan, amp);
        }
    }
}
