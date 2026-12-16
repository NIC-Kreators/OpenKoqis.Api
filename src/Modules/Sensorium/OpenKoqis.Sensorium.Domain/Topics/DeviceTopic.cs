using ErrorOr;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Sensorium.Domain.Topics;

/// <summary>
/// Recognized subtopic kinds under <c>devices/{deviceId}/{kind}</c>.
/// </summary>
public enum DeviceMessageKind
{
    Hello = 0,
    Telemetry = 1,
    Alert = 2,
    Status = 3,
}

/// <summary>
/// Parsed MQTT topic of the form <c>devices/{deviceId}/{hello|telemetry|alert|status}</c>.
/// </summary>
public readonly record struct DeviceTopic(DeviceId DeviceId, DeviceMessageKind Kind)
{
    public static ErrorOr<DeviceTopic> Parse(string topic)
        => throw new NotImplementedException();
}
