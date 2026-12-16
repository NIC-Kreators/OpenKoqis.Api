namespace OpenKoqis.Sensorium.Domain.Filtering;

/// <summary>
/// Outcome of evaluating a candidate fill-level reading against a device's recent <see cref="ReadingWindow"/>.
/// </summary>
public enum NoiseFilterDecision
{
    /// <summary>Normal reading accepted into the baseline window.</summary>
    Accepted = 0,

    /// <summary>Sustained drop indicating a bin cleaning; accepted and baseline window reset.</summary>
    AcceptedCleaningDrop = 1,

    /// <summary>Upward spike or unconfirmed glitch rejected without polluting the baseline window.</summary>
    RejectedSpike = 2,
}
