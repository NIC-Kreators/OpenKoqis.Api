using OpenKoqis.Sensorium.Domain.Telemetry;

namespace OpenKoqis.Sensorium.Domain.Filtering;

/// <summary>
/// Pluggable asymmetric 3-reading median filter alternative: suppresses single-reading spikes while confirming
/// sustained cleaning drops and resetting the baseline window.
/// </summary>
public sealed class AsymmetricMedianNoiseFilter(
    byte spikeTolerance = 20,
    byte cleaningDropThreshold = 25) : INoiseFilter
{
    private const int MinWarmUpCount = 3;

    public byte SpikeTolerance { get; } = spikeTolerance;
    public byte CleaningDropThreshold { get; } = cleaningDropThreshold;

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
        var median = AsymmetricHampelNoiseFilter.ComputeMedian(samples[..count]);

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

        if (candidate.Value - median > SpikeTolerance)
        {
            return NoiseFilterDecision.RejectedSpike;
        }

        window.Add(candidate.Value);
        return NoiseFilterDecision.Accepted;
    }
}
