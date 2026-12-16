namespace OpenKoqis.Demo.Persistence;

internal sealed class DemoBin
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;

    public double Latitude { get; set; }

    public double Longitude { get; set; }

    public int? FillPercent { get; set; }

    public double? DistanceCm { get; set; }

    public string? FillState { get; set; }

    public int? SmokeRaw { get; set; }

    public int? SmokeBaseline { get; set; }

    public string? SmokeState { get; set; }

    public long? WarmupLeftSeconds { get; set; }

    public long? UptimeSeconds { get; set; }

    public DateTimeOffset? LastTelemetryAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DemoDevice? Device { get; set; }

    public ICollection<DemoTelemetryReading> TelemetryHistory { get; set; } = [];
}
