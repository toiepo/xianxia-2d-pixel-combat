namespace BgmForge.Dsp;

/// <summary>
/// Deterministic xorshift64* PRNG for reproducible excitation noise and humanization.
/// </summary>
public sealed class SeededRng
{
    private ulong _state;

    public SeededRng(ulong seed)
    {
        _state = seed == 0 ? 0x9E3779B97F4A7C15UL : seed;
    }

    public ulong NextU64()
    {
        ulong x = _state;
        x ^= x >> 12;
        x ^= x << 25;
        x ^= x >> 27;
        _state = x;
        return x * 2685821657736338717UL;
    }

    /// <summary>Returns a uniform value in [0, 1).</summary>
    public double NextDouble() => (NextU64() >> 11) * (1.0 / (1UL << 53));

    /// <summary>Returns a uniform value in [-1, 1).</summary>
    public double NextBipolar() => NextDouble() * 2.0 - 1.0;

    /// <summary>Returns a uniform value in [min, max).</summary>
    public double NextRange(double min, double max) => min + (max - min) * NextDouble();
}

/// <summary>
/// 64-bit internal stereo mixing buffer (44.1 kHz) with extra tail samples for seamless loop wrap-around.
/// </summary>
public sealed class StereoBuffer
{
    public const int SampleRate = 44100;

    public double[] Left { get; private set; }
    public double[] Right { get; private set; }
    public int LoopSamples { get; }
    public int TailSamples { get; }
    public int TotalSamples { get; }
    public SeededRng Rng { get; }

    public StereoBuffer(int loopSamples, int tailSamples, ulong seed)
    {
        LoopSamples = loopSamples;
        TailSamples = tailSamples;
        TotalSamples = loopSamples + tailSamples;
        Left = new double[TotalSamples];
        Right = new double[TotalSamples];
        Rng = new SeededRng(seed);
    }

    public static double MidiToFreq(double midi) => 440.0 * Math.Pow(2.0, (midi - 69.0) / 12.0);

    public static (double GainL, double GainR) ConstantPowerPan(double pan)
    {
        double clamped = Math.Clamp(pan, -1.0, 1.0);
        double angle = (clamped + 1.0) * (Math.PI * 0.25);
        return (Math.Cos(angle), Math.Sin(angle));
    }

    public void AddMono(int sampleIndex, double sample, double pan, double gain)
    {
        if ((uint)sampleIndex >= (uint)TotalSamples)
        {
            return;
        }
        var (gl, gr) = ConstantPowerPan(pan);
        double s = sample * gain;
        Left[sampleIndex] += s * gl;
        Right[sampleIndex] += s * gr;
    }

    public void AddStereo(int sampleIndex, double sampleL, double sampleR, double gain)
    {
        if ((uint)sampleIndex >= (uint)TotalSamples)
        {
            return;
        }
        Left[sampleIndex] += sampleL * gain;
        Right[sampleIndex] += sampleR * gain;
    }

    /// <summary>
    /// Wraps [LoopSamples .. TotalSamples) back into [0 .. TailSamples) for a zero-click seamless loop.
    /// </summary>
    public (double[] OutL, double[] OutR) WrapTailIntoLoop()
    {
        var outL = new double[LoopSamples];
        var outR = new double[LoopSamples];
        Array.Copy(Left, outL, LoopSamples);
        Array.Copy(Right, outR, LoopSamples);

        for (int i = 0; i < TailSamples; i++)
        {
            int dst = i % LoopSamples;
            int src = LoopSamples + i;
            outL[dst] += Left[src];
            outR[dst] += Right[src];
        }

        return (outL, outR);
    }
}
