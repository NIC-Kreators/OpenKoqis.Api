using OpenKoqis.Sensorium.Domain.Telemetry;

namespace OpenKoqis.Sensorium.Domain.Filtering;

/// <summary>
/// Default asymmetric Hampel (median + MAD) noise filter:
/// rejects transient upward spikes (e.g. <c>50, 51, 50, 95, 52</c>) with zero delay after warm-up,
/// while passing sustained cleaning drops (e.g. <c>80, 81, 80, 10, 12</c>) and resetting the baseline window.
/// </summary>
public sealed class AsymmetricHampelNoiseFilter(
    double sigmaMultiplier = 3.0,
    double minSigma = 2.0,
    byte cleaningDropThreshold = 25,
    int minWarmUpCount = 3) : INoiseFilter
{
    private const double MadScaleFactor = 1.4826;

    public double SigmaMultiplier { get; } = sigmaMultiplier;
    public double MinSigma { get; } = minSigma;
    public byte CleaningDropThreshold { get; } = cleaningDropThreshold;
    public int MinWarmUpCount { get; } = minWarmUpCount;

    public NoiseFilterDecision Evaluate(ReadingWindow window, FillLevel candidate)
    {
        ArgumentNullException.ThrowIfNull(window);

        if (window.Count < MinWarmUpCount)
        {
            window.PendingDrop = null;
            window.Add(candidate.Value);
            return NoiseFilterDecision.Accepted;
        }

        Span<byte> samples = window.Count <= 64
            ? stackalloc byte[window.Count]
            : new byte[window.Count];
        var count = window.CopyTo(samples);
        var median = ComputeMedian(samples[..count]);

        if (median - candidate.Value >= CleaningDropThreshold)
        {
            if (window.PendingDrop is { } pending &&
                Math.Abs(candidate.Value - pending) <= CleaningDropThreshold)
            {
                window.Reset();
                window.Add(pending);
                window.Add(candidate.Value);
                return NoiseFilterDecision.AcceptedCleaningDrop;
            }

            window.PendingDrop = candidate.Value;
            return NoiseFilterDecision.RejectedSpike;
        }

        window.PendingDrop = null;

        Span<double> deviations = count <= 64
            ? stackalloc double[count]
            : new double[count];
        for (var i = 0; i < count; i++)
        {
            deviations[i] = Math.Abs(samples[i] - median);
        }

        var mad = ComputeMedian(deviations);
        var sigma = Math.Max(MadScaleFactor * mad, MinSigma);

        if (candidate.Value - median > SigmaMultiplier * sigma)
        {
            return NoiseFilterDecision.RejectedSpike;
        }

        window.Add(candidate.Value);
        return NoiseFilterDecision.Accepted;
    }

    internal static double ComputeMedian(Span<byte> values)
    {
        values.Sort();
        var mid = values.Length / 2;
        return (values.Length & 1) == 1
            ? values[mid]
            : (values[mid - 1] + values[mid]) / 2.0;
    }

    private static double ComputeMedian(Span<double> values)
    {
        values.Sort();
        var mid = values.Length / 2;
        return (values.Length & 1) == 1
            ? values[mid]
            : (values[mid - 1] + values[mid]) / 2.0;
    }
}
