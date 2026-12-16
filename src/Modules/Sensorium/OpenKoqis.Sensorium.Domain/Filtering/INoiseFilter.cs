using OpenKoqis.Sensorium.Domain.Telemetry;

namespace OpenKoqis.Sensorium.Domain.Filtering;

/// <summary>
/// Pluggable noise filter for per-device fill-level readings.
/// </summary>
public interface INoiseFilter
{
    /// <summary>
    /// Evaluates <paramref name="candidate"/> against the device's <paramref name="window"/>, updating the window
    /// when appropriate.
    /// </summary>
    NoiseFilterDecision Evaluate(ReadingWindow window, FillLevel candidate);
}
