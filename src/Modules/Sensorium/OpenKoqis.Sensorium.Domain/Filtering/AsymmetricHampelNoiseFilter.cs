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
    public double SigmaMultiplier { get; } = sigmaMultiplier;
    public double MinSigma { get; } = minSigma;
    public byte CleaningDropThreshold { get; } = cleaningDropThreshold;
    public int MinWarmUpCount { get; } = minWarmUpCount;

    public NoiseFilterDecision Evaluate(ReadingWindow window, FillLevel candidate)
        => throw new NotImplementedException();
}
