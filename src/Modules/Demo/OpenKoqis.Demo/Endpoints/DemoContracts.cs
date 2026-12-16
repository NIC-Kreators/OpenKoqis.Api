namespace OpenKoqis.Demo.Endpoints;

public sealed record CreateIituDemoRequest(
    string? Name = null,
    string? DeviceKey = null,
    string? DeviceName = null,
    string? Address = null,
    double? Latitude = null,
    double? Longitude = null);

public sealed record DemoDeviceResponse(
    Guid Id,
    string DeviceKey,
    string Name,
    string MqttTopic,
    DateTimeOffset? LastSeenAt,
    DateTimeOffset CreatedAt);

public sealed record DemoTelemetrySnapshotResponse(
    int FillPercent,
    double DistanceCm,
    string FillState,
    int SmokeRaw,
    int SmokeBaseline,
    string SmokeState,
    long WarmupLeftSeconds,
    long UptimeSeconds,
    DateTimeOffset RecordedAt);

public sealed record DemoBinResponse(
    Guid Id,
    string Name,
    string Address,
    double Latitude,
    double Longitude,
    DemoDeviceResponse? Device,
    DemoTelemetrySnapshotResponse? LatestTelemetry,
    DateTimeOffset CreatedAt);

public sealed record DemoBinDetailsResponse(
    Guid Id,
    string Name,
    string Address,
    double Latitude,
    double Longitude,
    DemoDeviceResponse? Device,
    DemoTelemetrySnapshotResponse? LatestTelemetry,
    IReadOnlyList<DemoTelemetrySnapshotResponse> History,
    DateTimeOffset CreatedAt);
