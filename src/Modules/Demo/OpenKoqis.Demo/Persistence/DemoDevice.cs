namespace OpenKoqis.Demo.Persistence;

internal sealed class DemoDevice
{
    public Guid Id { get; set; }

    public string DeviceKey { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public Guid BinId { get; set; }

    public DateTimeOffset? LastSeenAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DemoBin Bin { get; set; } = null!;
}
