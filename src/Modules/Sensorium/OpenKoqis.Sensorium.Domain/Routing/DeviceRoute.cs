using System.Diagnostics;
using OpenKoqis.Sensorium.Domain.Telemetry;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Sensorium.Domain.Routing;

/// <summary>
/// In-memory read model representing a device in Sensorium's routing table.
/// </summary>
[DebuggerDisplay("Device={DeviceId}, Bin={BinId}, Disabled={IsDisabled}")]
public sealed record DeviceRoute(
    DeviceId DeviceId,
    BinId? BinId,
    IReadOnlySet<DeviceCapability> Capabilities,
    bool IsDisabled,
    TimeSpan TelemetryInterval);
