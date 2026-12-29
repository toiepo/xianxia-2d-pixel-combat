namespace BgmForge.Dsp;

public readonly record struct MasterStats(
    double DurationSec,
    double EstimatedLufs,
    double PeakDbfs,
    double LoopSeamDeltaDb);

/// <summary>
/// Freeverb-style stereo hall reverb, 2-bar tail wrap-around, DC blocker, LUFS gain, and -1.5 dBFS soft-knee limiter.
/// </summary>
public static class ReverbAndMastering
{
    private sealed class CombFilter
    {
        private readonly double[] _buf;
        private int _idx;
        private double _store;
        private readonly double _damp1;
        private readonly double _damp2;
        private readonly double _feedback;

        public CombFilter(int size, double feedback, double damp)
        {
            _buf = new double[size];
            _feedback = feedback;
            _damp1 = damp;
            _damp2 = 1.0 - damp;
        }

        public double Process(double input)
        {
            double output = _buf[_idx];
            _store = output * _damp2 + _store * _damp1;
            _buf[_idx] = input + _store * _feedback;
            _idx++;
            if (_idx >= _buf.Length) _idx = 0;
            return output;
        }
    }

    private sealed class AllpassFilter
    {
        private readonly double[] _buf;
        private int _idx;
        private const double Feedback = 0.5;

        public AllpassFilter(int size) => _buf = new double[size];

        public double Process(double input)
        {
            double bufOut = _buf[_idx];
            double output = -input + bufOut;
            _buf[_idx] = input + bufOut * Feedback;
            _idx++;
            if (_idx >= _buf.Length) _idx = 0;
            return output;
        }
    }

    public static void ApplyStereoHallReverb(StereoBuffer buf, double wetMix, double roomSize, double damping)
    {
        // Classic Freeverb delay lengths tuned for 44.1 kHz with stereo offset.
        int[] combDelays = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 };
        int[] allpassDelays = { 556, 441, 341 };
        const int spread = 23;

        var combL = combDelays.Select(d => new CombFilter(d, roomSize, damping)).ToArray();
        var combR = combDelays.Select(d => new CombFilter(d + spread, roomSize, damping)).ToArray();
        var apL = allpassDelays.Select(d => new AllpassFilter(d)).ToArray();
        var apR = allpassDelays.Select(d => new AllpassFilter(d + spread)).ToArray();

        double dry = 1.0 - wetMix * 0.35;
        double wet = wetMix * 0.22;

        for (int i = 0; i < buf.TotalSamples; i++)
        {
            double inL = buf.Left[i];
            double inR = buf.Right[i];
            double monoIn = (inL + inR) * 0.5;

            double sumL = 0.0;
            double sumR = 0.0;
            for (int c = 0; c < combL.Length; c++)
            {
                sumL += combL[c].Process(monoIn);
                sumR += combR[c].Process(monoIn);
            }

            for (int a = 0; a < apL.Length; a++)
            {
                sumL = apL[a].Process(sumL);
                sumR = apR[a].Process(sumR);
            }

            buf.Left[i] = inL * dry + sumL * wet;
            buf.Right[i] = inR * dry + sumR * wet;
        }
    }

    public static (double[] OutL, double[] OutR, MasterStats Stats) MasterAndAnalyze(
        StereoBuffer buf,
        double targetLufs = -14.0,
        double ceilingDbfs = -1.5)
    {
        var (outL, outR) = buf.WrapTailIntoLoop();
        int n = outL.Length;

        // Gentle DC blocker (~20 Hz) to ensure clean headroom and no offset.
        double dcR = 0.9972;
        double xPrevL = 0.0, yPrevL = 0.0, xPrevR = 0.0, yPrevR = 0.0;
        double sumSq = 0.0;

        for (int i = 0; i < n; i++)
        {
            double xL = outL[i];
            double xR = outR[i];
            if (!double.IsFinite(xL)) xL = 0.0;
            if (!double.IsFinite(xR)) xR = 0.0;

            double yL = xL - xPrevL + dcR * yPrevL;
            double yR = xR - xPrevR + dcR * yPrevR;
            xPrevL = xL; yPrevL = yL;
            xPrevR = xR; yPrevR = yR;

            outL[i] = yL;
            outR[i] = yR;
            sumSq += 0.5 * (yL * yL + yR * yR);
        }

        double rms = Math.Sqrt(Math.Max(sumSq / n, 1e-12));
        // Approximate integrated loudness in LUFS using stereo RMS (~ -0.691 K-weight offset approximation).
        double currentLufs = 20.0 * Math.Log10(rms) - 0.691;
        double makeupDb = Math.Clamp(targetLufs - currentLufs, -12.0, 24.0);
        double makeupGain = Math.Pow(10.0, makeupDb / 20.0);

        double ceilingLin = Math.Pow(10.0, ceilingDbfs / 20.0); // ~0.8414 for -1.5 dBFS
        double kneeStart = ceilingLin * 0.72;
        double kneeSpan = ceilingLin - kneeStart;

        double finalSumSq = 0.0;
        double peak = 0.0;

        for (int i = 0; i < n; i++)
        {
            double sL = SoftKneeLimit(outL[i] * makeupGain, kneeStart, kneeSpan, ceilingLin);
            double sR = SoftKneeLimit(outR[i] * makeupGain, kneeStart, kneeSpan, ceilingLin);
            outL[i] = sL;
            outR[i] = sR;

            double p = Math.Max(Math.Abs(sL), Math.Abs(sR));
            if (p > peak) peak = p;
            finalSumSq += 0.5 * (sL * sL + sR * sR);
        }

        // Cross-fade a tiny 2ms safety edge across seam? Wrap-around already matches continuously; measure delta.
        double seamDelta = Math.Max(Math.Abs(outL[n - 1] - outL[0]), Math.Abs(outR[n - 1] - outR[0]));
        double seamDeltaDb = 20.0 * Math.Log10(Math.Max(seamDelta, 1e-9));
        double finalRms = Math.Sqrt(Math.Max(finalSumSq / n, 1e-12));
        double finalLufs = 20.0 * Math.Log10(finalRms) - 0.691;
        double peakDbfs = 20.0 * Math.Log10(Math.Max(peak, 1e-9));
        double durationSec = (double)n / StereoBuffer.SampleRate;

        return (outL, outR, new MasterStats(durationSec, finalLufs, peakDbfs, seamDeltaDb));
    }

    private static double SoftKneeLimit(double x, double kneeStart, double kneeSpan, double ceiling)
    {
        double absX = Math.Abs(x);
        if (absX <= kneeStart) return x;
        double excess = (absX - kneeStart) / kneeSpan;
        double limited = kneeStart + kneeSpan * Math.Tanh(excess);
        return Math.CopySign(Math.Min(limited, ceiling), x);
    }
}
