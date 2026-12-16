namespace OpenKoqis.Demo.Persistence;

internal sealed class DemoTelemetryReading
{
    public Guid Id { get; set; }

    public Guid BinId { get; set; }

    public Guid DeviceId { get; set; }

    public int FillPercent { get; set; }

    public double DistanceCm { get; set; }

    public string FillState { get; set; } = string.Empty;

    public int SmokeRaw { get; set; }

    public int SmokeBaseline { get; set; }

    public string SmokeState { get; set; } = string.Empty;

    public long WarmupLeftSeconds { get; set; }

    public long UptimeSeconds { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }

    public DemoBin Bin { get; set; } = null!;
}
