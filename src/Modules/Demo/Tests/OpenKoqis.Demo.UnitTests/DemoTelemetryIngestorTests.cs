using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OpenKoqis.Demo.Mqtt;
using OpenKoqis.Demo.Persistence;

namespace OpenKoqis.Demo.UnitTests;

public sealed class DemoTelemetryIngestorTests
{
    private static DemoDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<DemoDbContext>()
            .UseInMemoryDatabase($"demo-tests-{Guid.NewGuid()}")
            .Options;

        return new DemoDbContext(options);
    }

    [Test]
    [Arguments("devices/smartbin-01/telemetry", true, "smartbin-01")]
    [Arguments("devices/550e8400-e29b-41d4-a716-446655440000/telemetry", true, "550e8400-e29b-41d4-a716-446655440000")]
    [Arguments("DEVICES/SmartBin-01/TELEMETRY", true, "SmartBin-01")]
    [Arguments("devices/smartbin-01/status", false, "")]
    [Arguments("telemetry", false, "")]
    [Arguments("", false, "")]
    public void TryExtractDeviceIdentifier_parses_expected_topics(string topic, bool expectedOk, string expectedId)
    {
        var ok = DemoTelemetryIngestor.TryExtractDeviceIdentifier(topic, out var identifier);

        ok.Should().Be(expectedOk);
        identifier.Should().Be(expectedId);
    }

    [Test]
    public async Task IngestAsync_updates_bin_latest_telemetry_and_appends_history_by_device_key()
    {
        await using var db = CreateDbContext();

        var binId = Guid.CreateVersion7();
        var deviceId = Guid.CreateVersion7();
        db.Bins.Add(new DemoBin
        {
            Id = binId,
            Name = "IITU SmartBin-01",
            Address = "34/1 Manas St, Almaty (IITU)",
            Latitude = 43.235146,
            Longitude = 76.909746,
            CreatedAt = DateTimeOffset.UtcNow,
            Device = new DemoDevice
            {
                Id = deviceId,
                DeviceKey = "smartbin-01",
                Name = "SmartBin-01 ESP32",
                BinId = binId,
                CreatedAt = DateTimeOffset.UtcNow,
            },
        });
        await db.SaveChangesAsync();

        var ingestor = new DemoTelemetryIngestor(db, NullLogger<DemoTelemetryIngestor>.Instance);
        const string espPayload =
            """{"fill":78,"distance":11.9,"fillState":"warn","smoke":410,"baseline":380,"smokeState":"ok","warmupLeft":0,"uptime":145,"clients":1}""";

        var handled = await ingestor.IngestAsync("devices/SmartBin-01/telemetry", espPayload, CancellationToken.None);

        handled.Should().BeTrue();

        var bin = await db.Bins.Include(b => b.Device).SingleAsync(b => b.Id == binId);
        bin.FillPercent.Should().Be(78);
        bin.DistanceCm.Should().BeApproximately(11.9, 0.001);
        bin.FillState.Should().Be("warn");
        bin.SmokeRaw.Should().Be(410);
        bin.SmokeBaseline.Should().Be(380);
        bin.SmokeState.Should().Be("ok");
        bin.WarmupLeftSeconds.Should().Be(0);
        bin.UptimeSeconds.Should().Be(145);
        bin.LastTelemetryAt.Should().NotBeNull();
        bin.Device!.LastSeenAt.Should().NotBeNull();

        var history = await db.TelemetryReadings.Where(r => r.BinId == binId).ToListAsync();
        history.Should().HaveCount(1);
        history[0].FillPercent.Should().Be(78);
        history[0].DeviceId.Should().Be(deviceId);
    }

    [Test]
    public async Task IngestAsync_matches_device_by_guid_id()
    {
        await using var db = CreateDbContext();

        var binId = Guid.CreateVersion7();
        var deviceId = Guid.CreateVersion7();
        db.Bins.Add(new DemoBin
        {
            Id = binId,
            Name = "IITU SmartBin-02",
            Address = "34/1 Manas St, Almaty (IITU)",
            Latitude = 43.235146,
            Longitude = 76.909746,
            CreatedAt = DateTimeOffset.UtcNow,
            Device = new DemoDevice
            {
                Id = deviceId,
                DeviceKey = "smartbin-02",
                Name = "SmartBin-02 ESP32",
                BinId = binId,
                CreatedAt = DateTimeOffset.UtcNow,
            },
        });
        await db.SaveChangesAsync();

        var ingestor = new DemoTelemetryIngestor(db, NullLogger<DemoTelemetryIngestor>.Instance);
        const string espPayload =
            """{"fill":95,"distance":6.5,"fillState":"full","smoke":700,"baseline":380,"smokeState":"alarm","warmupLeft":0,"uptime":300}""";

        var handled = await ingestor.IngestAsync($"devices/{deviceId}/telemetry", espPayload, CancellationToken.None);

        handled.Should().BeTrue();
        var bin = await db.Bins.SingleAsync(b => b.Id == binId);
        bin.FillPercent.Should().Be(95);
        bin.SmokeState.Should().Be("alarm");
    }

    [Test]
    public async Task IngestAsync_returns_false_for_unknown_device_or_invalid_json()
    {
        await using var db = CreateDbContext();
        var ingestor = new DemoTelemetryIngestor(db, NullLogger<DemoTelemetryIngestor>.Instance);

        var unknownDevice = await ingestor.IngestAsync(
            "devices/non-existent/telemetry",
            """{"fill":10,"distance":33.0,"fillState":"ok","smoke":380,"baseline":380,"smokeState":"ok","warmupLeft":0,"uptime":10}""",
            CancellationToken.None);

        var badJson = await ingestor.IngestAsync(
            "devices/smartbin-01/telemetry",
            "not-json",
            CancellationToken.None);

        unknownDevice.Should().BeFalse();
        badJson.Should().BeFalse();
    }

    [Test]
    [Arguments("tcp://localhost:1883", true, "localhost", 1883)]
    [Arguments("http://127.0.0.1:1884", true, "127.0.0.1", 1884)]
    [Arguments("openkoqis-mqtt:1883", true, "openkoqis-mqtt", 1883)]
    public void DemoMqttOptions_TryParseEndpoint_handles_aspire_formats(string raw, bool expectedOk, string expectedHost, int expectedPort)
    {
        var ok = DemoMqttOptions.TryParseEndpoint(raw, out var host, out var port);

        ok.Should().Be(expectedOk);
        host.Should().Be(expectedHost);
        port.Should().Be(expectedPort);
    }
}
