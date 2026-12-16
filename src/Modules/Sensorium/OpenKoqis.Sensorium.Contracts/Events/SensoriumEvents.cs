using OpenKoqis.Shared.Kernel.Events;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Sensorium.Contracts.Events;

/// <summary>
/// Published when a device sends a <c>hello</c> handshake message on connect.
/// Downstream modules (e.g. BinVentory) use this to record firmware version, capabilities, and mark a device
/// <c>Provisioned</c>.
/// </summary>
public sealed record DeviceHelloReceived(
    Guid MessageId,
    DeviceId DeviceId,
    string FirmwareVersion,
    IReadOnlyList<string> Capabilities,
    string? Radio,
    int? Rssi,
    DateTime OccurredAt) : IDomainEvent;

/// <summary>
/// Published when a known device sends a message that does not produce a bin reading (e.g. telemetry from an
/// unassigned device, or a <c>status: online</c> message) so downstream modules can refresh <c>LastSeenAt</c>.
/// </summary>
public sealed record DeviceSeen(
    DeviceId DeviceId,
    DateTime SeenAt,
    DateTime OccurredAt) : IDomainEvent;

/// <summary>
/// Published for every telemetry reading that passes validation, capability filtering, and noise cleaning.
/// Carries all fields Sensorium can produce; each subscribing module maps only the fields its own domain needs.
/// </summary>
public sealed record BinReadingAccepted(
    Guid MessageId,
    BinId BinId,
    DeviceId DeviceId,
    byte? FillLevel,
    double? TemperatureC,
    bool? IsSmokeDetected,
    DateTime GatheredAt,
    string? AdditionalComment,
    DateTime OccurredAt) : IDomainEvent;

/// <summary>
/// Published immediately when a device raises an alert (bypassing noise filtering) or when an installed device
/// remains <c>offline</c> beyond the disconnect threshold.
/// </summary>
public sealed record BinAlertRaised(
    Guid MessageId,
    BinId BinId,
    DeviceId DeviceId,
    string AlertType,
    DateTime GatheredAt,
    DateTime OccurredAt) : IDomainEvent;
