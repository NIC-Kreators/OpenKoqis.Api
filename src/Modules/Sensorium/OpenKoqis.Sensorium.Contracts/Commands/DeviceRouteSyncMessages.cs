using OpenKoqis.Shared.Kernel.Events;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Sensorium.Contracts.Commands;

/// <summary>
/// Instructs Sensorium to add or refresh a device entry in its in-memory routing table.
/// </summary>
public sealed record RegisterDeviceRoute(
    DeviceId DeviceId,
    IReadOnlyList<string> Capabilities,
    TimeSpan? TelemetryInterval,
    DateTime OccurredAt) : IDomainEvent;

/// <summary>
/// Instructs Sensorium to update the allowed sensor capabilities for a known device route.
/// </summary>
public sealed record UpdateDeviceRouteCapabilities(
    DeviceId DeviceId,
    IReadOnlyList<string> Capabilities,
    DateTime OccurredAt) : IDomainEvent;

/// <summary>
/// Instructs Sensorium to bind a device route to an active bin installation and reset its noise-filter window.
/// </summary>
public sealed record BindDeviceRouteToBin(
    DeviceId DeviceId,
    BinId BinId,
    DateTime OccurredAt) : IDomainEvent;

/// <summary>
/// Instructs Sensorium to unbind a device route from its bin and clear its noise-filter window and offline timer.
/// </summary>
public sealed record UnbindDeviceRouteFromBin(
    DeviceId DeviceId,
    BinId BinId,
    DateTime OccurredAt) : IDomainEvent;

/// <summary>
/// Instructs Sensorium to ignore messages from a disabled device until re-enabled.
/// </summary>
public sealed record DisableDeviceRoute(
    DeviceId DeviceId,
    DateTime OccurredAt) : IDomainEvent;

/// <summary>
/// Instructs Sensorium to resume accepting messages for a previously disabled device.
/// </summary>
public sealed record EnableDeviceRoute(
    DeviceId DeviceId,
    BinId? ActiveBinId,
    DateTime OccurredAt) : IDomainEvent;

/// <summary>
/// Instructs Sensorium to remove a retired device from its routing table permanently.
/// </summary>
public sealed record RetireDeviceRoute(
    DeviceId DeviceId,
    DateTime OccurredAt) : IDomainEvent;
