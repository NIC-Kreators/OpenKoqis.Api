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
    public byte SpikeTolerance { get; } = spikeTolerance;
    public byte CleaningDropThreshold { get; } = cleaningDropThreshold;

    public NoiseFilterDecision Evaluate(ReadingWindow window, FillLevel candidate)
        => throw new NotImplementedException();
}
