using System.Diagnostics;

namespace OpenKoqis.Sensorium.Domain.Telemetry;

/// <summary>
/// Sensor capabilities a device may report in Sensorium.
/// </summary>
public enum DeviceCapability
{
    FillLevel = 0,
    Temperature = 1,
    Smoke = 2,
}

/// <summary>
/// Alert kinds recognized by Sensorium from device alert frames or disconnect monitoring.
/// </summary>
public enum DeviceAlertKind
{
    AlmostFull = 0,
    Disconnected = 1,
    SmokeDetected = 2,
    LifeDetected = 3,
    RealShitDetected = 4,
}

/// <summary>
/// A validated sensor reading inside Sensorium.
/// </summary>
[DebuggerDisplay("Fill={FillLevel}, Temp={Temperature}, Smoke={IsSmokeDetected}, At={GatheredAt:O}")]
public sealed record SensorReading(
    FillLevel? FillLevel,
    Temperature? Temperature,
    bool? IsSmokeDetected,
    DateTime GatheredAt,
    string? AdditionalComment = null);
