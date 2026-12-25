using System;
using NineSolsMusicReplacer;

namespace PackTool;

/// <summary>
/// Integrated loudness (ITU-R BS.1770-4 / EBU R128) plus simple peak/RMS statistics.
/// K-weighting: high-shelf pre-filter + RLB high-pass per channel, 400 ms blocks with 100 ms hop,
/// -70 LUFS absolute gate and -10 LU relative gate. Channel weights for mono/stereo are 1.0.
/// Not wired into the UI yet: kept as a ready helper for measuring track loudness later.
/// </summary>
internal static class Loudness
{
    public sealed class Result
    {
        public double IntegratedLufs;
        public double MaxMomentaryLufs;
        public double MaxShortTermLufs;
        public double PeakDbfs;
        public double RmsDbfs;
    }

    public static Result Analyze(DecodedAudio audio)
    {
        int sr = audio.SampleRate;
        int ch = audio.Channels;
        int frames = audio.Frames;
        var res = new Result();

        // K-weighting coefficients for this sample rate (same derivation as libebur128 / pyloudnorm).
        Biquad shelf = Shelf(sr);
        Biquad hp = HighPass(sr);

        int block400 = (int)Math.Round(0.400 * sr);
        int hop = (int)Math.Round(0.100 * sr);
        int block3s = (int)Math.Round(3.000 * sr);
        if (block400 > frames) block400 = frames;
        if (hop < 1) hop = 1;
        if (block3s > frames) block3s = frames;
        int nb400 = frames >= block400 ? (frames - block400) / hop + 1 : 0;
        int nb3s = frames >= block3s ? (frames - block3s) / hop + 1 : 0;
        var z400 = new double[Math.Max(nb400, 0)];
        var z3 = new double[Math.Max(nb3s, 0)];

        double sumSqAll = 0;
        double peak = 0;

        for (int c = 0; c < ch; c++)
        {
            // K-weight this channel, then build a prefix sum of squares for block energies.
            double s1 = 0, s2 = 0, h1 = 0, h2 = 0;
            double maxAbs = 0;
            var prefix = new double[frames + 1];
            for (int i = 0; i < frames; i++)
            {
                double x = audio.Samples[i * ch + c];
                double a = Math.Abs(x);
                if (a > maxAbs) maxAbs = a;
                sumSqAll += x * x;

                // Direct Form II transposed biquads.
                double y1 = shelf.B0 * x + s1;
                s1 = shelf.B1 * x - shelf.A1 * y1 + s2;
                s2 = shelf.B2 * x - shelf.A2 * y1;

                double y2 = hp.B0 * y1 + h1;
                h1 = hp.B1 * y1 - hp.A1 * y2 + h2;
                h2 = hp.B2 * y1 - hp.A2 * y2;

                double v = y2;
                prefix[i + 1] = prefix[i] + v * v;
            }
            if (maxAbs > peak) peak = maxAbs;

            for (int b = 0; b < nb400; b++)
            {
                int s = b * hop;
                z400[b] += (prefix[s + block400] - prefix[s]) / block400;
            }
            for (int b = 0; b < nb3s; b++)
            {
                int s = b * hop;
                z3[b] += (prefix[s + block3s] - prefix[s]) / block3s;
            }
        }

        res.PeakDbfs = peak > 0 ? 20 * Math.Log10(peak) : -200;
        double meanSq = sumSqAll / Math.Max(1, (double)frames * ch);
        res.RmsDbfs = meanSq > 0 ? 10 * Math.Log10(meanSq) : -200;

        if (nb400 == 0)
        {
            res.IntegratedLufs = -200;
            res.MaxMomentaryLufs = -200;
            res.MaxShortTermLufs = -200;
            return res;
        }

        double maxM = -200;
        for (int b = 0; b < nb400; b++)
        {
            double l = LoudnessOf(z400[b]);
            if (l > maxM) maxM = l;
        }
        res.MaxMomentaryLufs = maxM;

        double maxS = -200;
        for (int b = 0; b < nb3s; b++)
        {
            double l = LoudnessOf(z3[b]);
            if (l > maxS) maxS = l;
        }
        res.MaxShortTermLufs = maxS;

        // Integrated loudness with gating (-70 LUFS absolute, -10 LU relative).
        double sumAbs = 0;
        int countAbs = 0;
        for (int b = 0; b < nb400; b++)
        {
            if (LoudnessOf(z400[b]) > -70.0)
            {
                sumAbs += z400[b];
                countAbs++;
            }
        }
        if (countAbs == 0)
        {
            res.IntegratedLufs = -200;
            return res;
        }
        double relThreshold = LoudnessOf(sumAbs / countAbs) - 10.0;
        double sumRel = 0;
        int countRel = 0;
        for (int b = 0; b < nb400; b++)
        {
            double l = LoudnessOf(z400[b]);
            if (l > -70.0 && l > relThreshold)
            {
                sumRel += z400[b];
                countRel++;
            }
        }
        res.IntegratedLufs = countRel > 0 ? LoudnessOf(sumRel / countRel) : -200;
        return res;
    }

    private static double LoudnessOf(double z) => z > 0 ? -0.691 + 10.0 * Math.Log10(z) : -200.0;

    private struct Biquad
    {
        public double B0, B1, B2, A1, A2;
    }

    private static Biquad Shelf(int fs)
    {
        const double f0 = 1681.974450955533;
        const double G = 3.999843853973347;
        const double Q = 0.7071752369554196;
        double K = Math.Tan(Math.PI * f0 / fs);
        double Vh = Math.Pow(10.0, G / 20.0);
        double Vb = Math.Pow(Vh, 0.4996667741545416);
        double a0 = 1.0 + K / Q + K * K;
        return new Biquad
        {
            B0 = (Vh + Vb * K / Q + K * K) / a0,
            B1 = 2.0 * (K * K - Vh) / a0,
            B2 = (Vh - Vb * K / Q + K * K) / a0,
            A1 = 2.0 * (K * K - 1.0) / a0,
            A2 = (1.0 - K / Q + K * K) / a0,
        };
    }

    private static Biquad HighPass(int fs)
    {
        const double f0 = 38.13547087602444;
        const double Q = 0.5003270373238773;
        double K = Math.Tan(Math.PI * f0 / fs);
        double a0 = 1.0 + K / Q + K * K;
        return new Biquad
        {
            B0 = 1.0,
            B1 = -2.0,
            B2 = 1.0,
            A1 = 2.0 * (K * K - 1.0) / a0,
            A2 = (1.0 - K / Q + K * K) / a0,
        };
    }
}
