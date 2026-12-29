namespace BgmForge.Dsp;

/// <summary>
/// Karplus-Strong plucked Eastern string instruments: Guzheng, Pipa, and Guqin.
/// </summary>
public static class PluckedInstruments
{
    public static void RenderGuzheng(
        StereoBuffer buf,
        int startSample,
        double midi,
        double durationSec,
        double velocity,
        double pan = 0.0,
        double gain = 0.34)
    {
        double freq = StereoBuffer.MidiToFreq(midi);
        int maxLen = (int)(durationSec * StereoBuffer.SampleRate);
        int delayLen = Math.Max(4, (int)Math.Round(StereoBuffer.SampleRate / freq));
        double[] line = new double[delayLen];

        // Soft-filtered noise burst shaped like a finger/plectrum pluck.
        double lp = 0.0;
        double exciteBright = Math.Clamp(0.28 + velocity * 0.36, 0.25, 0.68);
        for (int i = 0; i < delayLen; i++)
        {
            double raw = buf.Rng.NextBipolar();
            lp += (raw - lp) * exciteBright;
            double pickPos = Math.Sin(Math.PI * i / delayLen);
            line[i] = lp * (0.45 + 0.55 * pickPos);
        }

        // Remove DC from excitation.
        RemoveDc(line);

        // Warm resonant decay with gentle pitch-scaled damping.
        double decay = Math.Clamp(0.9968 - (freq - 220.0) * 0.0000022, 0.9905, 0.9978);
        double damp = Math.Clamp(0.56 + (velocity - 0.5) * 0.12, 0.44, 0.68);
        double prev = 0.0;
        int idx = 0;

        // Subtle sympathetic second harmonic shimmer for Guzheng body character.
        double bodyPhase = 0.0;
        double bodyInc = (2.0 * Math.PI * freq * 2.0) / StereoBuffer.SampleRate;
        double amp = Math.Clamp(velocity, 0.05, 1.2) * gain;

        for (int n = 0; n < maxLen; n++)
        {
            double s = line[idx];
            double next = line[(idx + 1) % delayLen];
            double avg = 0.5 * (s + next);
            double filtered = prev + (avg - prev) * damp;
            prev = filtered;
            line[idx] = filtered * decay;
            idx = (idx + 1) % delayLen;

            double t = (double)n / StereoBuffer.SampleRate;
            double fadeOut = n > maxLen - 1200 ? (double)(maxLen - n) / 1200.0 : 1.0;
            double body = Math.Sin(bodyPhase) * Math.Exp(-t * 4.8) * 0.075;
            bodyPhase += bodyInc;

            buf.AddMono(startSample + n, (s + body) * fadeOut, pan, amp);
        }
    }

    public static void RenderPipa(
        StereoBuffer buf,
        int startSample,
        double midi,
        double durationSec,
        double velocity,
        double pan = 0.0,
        double gain = 0.30)
    {
        double freq = StereoBuffer.MidiToFreq(midi);
        int maxLen = (int)(durationSec * StereoBuffer.SampleRate);
        int delayLen = Math.Max(4, (int)Math.Round(StereoBuffer.SampleRate / freq));
        double[] line = new double[delayLen];

        // Crisp, bright plectrum excitation.
        double lp = 0.0;
        for (int i = 0; i < delayLen; i++)
        {
            double raw = buf.Rng.NextBipolar();
            lp += (raw - lp) * 0.62;
            double sharp = Math.Pow(Math.Sin(Math.PI * i / delayLen), 0.55);
            line[i] = (raw * 0.25 + lp * 0.75) * sharp;
        }
        RemoveDc(line);

        double decay = Math.Clamp(0.9922 - (freq - 300.0) * 0.0000025, 0.9840, 0.9942);
        double damp = 0.74;
        double prev = 0.0;
        int idx = 0;
        double amp = Math.Clamp(velocity, 0.05, 1.2) * gain;

        for (int n = 0; n < maxLen; n++)
        {
            double s = line[idx];
            double next = line[(idx + 1) % delayLen];
            double avg = 0.5 * (s + next);
            double filtered = prev + (avg - prev) * damp;
            prev = filtered;
            line[idx] = filtered * decay;
            idx = (idx + 1) % delayLen;

            double fadeOut = n > maxLen - 600 ? (double)(maxLen - n) / 600.0 : 1.0;
            buf.AddMono(startSample + n, s * fadeOut, pan, amp);
        }
    }

    public static void RenderPipaTremolo(
        StereoBuffer buf,
        int startSample,
        double midi,
        int strokeCount,
        int samplesPerStroke,
        double velocity,
        double pan = 0.0,
        double gain = 0.26)
    {
        for (int i = 0; i < strokeCount; i++)
        {
            double alt = (i % 2 == 0) ? 1.0 : 0.80;
            double accent = (i % 4 == 0) ? 1.08 : 0.96;
            double jitter = buf.Rng.NextRange(0.93, 1.05);
            double dur = (samplesPerStroke * 1.65) / StereoBuffer.SampleRate;
            RenderPipa(buf, startSample + i * samplesPerStroke, midi, dur, velocity * alt * accent * jitter, pan, gain);
        }
    }

    public static void RenderGuqin(
        StereoBuffer buf,
        int startSample,
        double midi,
        double durationSec,
        double velocity,
        double glideSemitones = 0.0,
        double pan = 0.0,
        double gain = 0.40)
    {
        // Oversized ring buffer so downward pitch glides never overrun delay length.
        double startFreq = StereoBuffer.MidiToFreq(midi);
        double lowestFreq = StereoBuffer.MidiToFreq(midi + Math.Min(0.0, glideSemitones));
        int bufSize = Math.Max(32, (int)Math.Ceiling(StereoBuffer.SampleRate / lowestFreq) + 8);
        int initDelay = Math.Clamp((int)Math.Round(StereoBuffer.SampleRate / startFreq), 4, bufSize - 4);
        double[] ring = new double[bufSize];

        // Warm deep silk-string pluck.
        double lp = 0.0;
        for (int i = 0; i < initDelay; i++)
        {
            double raw = buf.Rng.NextBipolar();
            lp += (raw - lp) * 0.20;
            double env = Math.Sin(Math.PI * i / initDelay);
            ring[i] = lp * env;
        }
        RemoveDc(ring, initDelay);

        int maxLen = (int)(durationSec * StereoBuffer.SampleRate);
        int writeIdx = 0;
        double prev = 0.0;
        double amp = Math.Clamp(velocity, 0.05, 1.2) * gain;
        double subPhase = 0.0;

        for (int n = 0; n < maxLen; n++)
        {
            double tNorm = (double)n / maxLen;
            double glideFactor = tNorm < 0.18 ? 0.0 : Math.Clamp((tNorm - 0.18) / 0.50, 0.0, 1.0);
            double curMidi = midi + glideSemitones * (glideFactor * glideFactor * (3.0 - 2.0 * glideFactor));
            double curFreq = StereoBuffer.MidiToFreq(curMidi);
            double delay = Math.Clamp(StereoBuffer.SampleRate / curFreq, 4.0, bufSize - 3.0);

            double readPos = writeIdx - delay;
            while (readPos < 0.0) readPos += bufSize;
            int r0 = (int)readPos;
            int r1 = (r0 + 1) % bufSize;
            double frac = readPos - r0;
            double s = ring[r0] * (1.0 - frac) + ring[r1] * frac;

            int rNext = (r0 + 1) % bufSize;
            double avg = 0.5 * (s + ring[rNext]);
            double filtered = prev + (avg - prev) * 0.42;
            prev = filtered;
            ring[writeIdx] = filtered * 0.9968;
            writeIdx = (writeIdx + 1) % bufSize;

            // Gentle wooden body fundamental support.
            double t = (double)n / StereoBuffer.SampleRate;
            double sub = Math.Sin(subPhase) * Math.Exp(-t * 2.1) * 0.22;
            subPhase += (2.0 * Math.PI * curFreq) / StereoBuffer.SampleRate;

            double fadeOut = n > maxLen - 2200 ? (double)(maxLen - n) / 2200.0 : 1.0;
            buf.AddMono(startSample + n, (s * 1.15 + sub) * fadeOut, pan, amp);
        }
    }

    private static void RemoveDc(double[] data, int count = -1)
    {
        int n = count < 0 ? data.Length : Math.Min(count, data.Length);
        if (n <= 0) return;
        double sum = 0.0;
        for (int i = 0; i < n; i++) sum += data[i];
        double mean = sum / n;
        for (int i = 0; i < n; i++) data[i] -= mean;
    }
}
