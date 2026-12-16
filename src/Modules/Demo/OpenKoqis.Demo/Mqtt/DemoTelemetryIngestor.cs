using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OpenKoqis.Demo.Persistence;

namespace OpenKoqis.Demo.Mqtt;

internal sealed class DemoTelemetryIngestor(
    DemoDbContext dbContext,
    ILogger<DemoTelemetryIngestor> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static bool TryExtractDeviceIdentifier(string topic, out string deviceIdentifier)
    {
        deviceIdentifier = string.Empty;
        if (string.IsNullOrWhiteSpace(topic))
            return false;

        var segments = topic.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segments.Length != 3
            || !segments[0].Equals("devices", StringComparison.OrdinalIgnoreCase)
            || !segments[2].Equals("telemetry", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(segments[1]))
        {
            return false;
        }

        deviceIdentifier = segments[1];
        return true;
    }

    public async Task<bool> IngestAsync(string topic, string rawPayload, CancellationToken cancellationToken)
    {
        if (!TryExtractDeviceIdentifier(topic, out var deviceIdentifier))
        {
            logger.LogWarning("Ignoring MQTT message on unexpected topic '{Topic}'", topic);
            return false;
        }

        DemoTelemetryPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<DemoTelemetryPayload>(rawPayload, JsonOptions);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Invalid JSON telemetry payload on topic '{Topic}': {Payload}", topic, rawPayload);
            return false;
        }

        if (payload is null)
        {
            logger.LogWarning("Empty telemetry payload on topic '{Topic}'", topic);
            return false;
        }

        var normalizedKey = deviceIdentifier.Trim().ToLowerInvariant();
        var isGuid = Guid.TryParse(deviceIdentifier, out var parsedId);

        var device = await dbContext.Devices
            .Include(d => d.Bin)
            .FirstOrDefaultAsync(
                d => d.DeviceKey == normalizedKey || (isGuid && d.Id == parsedId),
                cancellationToken);

        if (device is null)
        {
            logger.LogWarning("No demo device found for MQTT identifier '{DeviceIdentifier}' (topic '{Topic}')", deviceIdentifier, topic);
            return false;
        }

        var now = DateTimeOffset.UtcNow;

        device.LastSeenAt = now;

        device.Bin.FillPercent = payload.Fill;
        device.Bin.DistanceCm = payload.Distance;
        device.Bin.FillState = payload.FillState;
        device.Bin.SmokeRaw = payload.Smoke;
        device.Bin.SmokeBaseline = payload.Baseline;
        device.Bin.SmokeState = payload.SmokeState;
        device.Bin.WarmupLeftSeconds = payload.WarmupLeft;
        device.Bin.UptimeSeconds = payload.Uptime;
        device.Bin.LastTelemetryAt = now;

        dbContext.TelemetryReadings.Add(new DemoTelemetryReading
        {
            Id = Guid.CreateVersion7(),
            BinId = device.BinId,
            DeviceId = device.Id,
            FillPercent = payload.Fill,
            DistanceCm = payload.Distance,
            FillState = payload.FillState,
            SmokeRaw = payload.Smoke,
            SmokeBaseline = payload.Baseline,
            SmokeState = payload.SmokeState,
            WarmupLeftSeconds = payload.WarmupLeft,
            UptimeSeconds = payload.Uptime,
            ReceivedAt = now,
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Saved demo telemetry for bin '{BinName}' ({BinId}) from device '{DeviceKey}': fill={Fill}% ({FillState}), smoke={Smoke} ({SmokeState})",
            device.Bin.Name,
            device.BinId,
            device.DeviceKey,
            payload.Fill,
            payload.FillState,
            payload.Smoke,
            payload.SmokeState);

        return true;
    }
}
