using System.Text.Json.Serialization;

namespace OpenKoqis.Demo.Mqtt;

internal sealed record DemoTelemetryPayload
{
    [JsonPropertyName("fill")]
    public int Fill { get; init; }

    [JsonPropertyName("distance")]
    public double Distance { get; init; }

    [JsonPropertyName("fillState")]
    public string FillState { get; init; } = "error";

    [JsonPropertyName("smoke")]
    public int Smoke { get; init; }

    [JsonPropertyName("baseline")]
    public int Baseline { get; init; }

    [JsonPropertyName("smokeState")]
    public string SmokeState { get; init; } = "warmup";

    [JsonPropertyName("warmupLeft")]
    public long WarmupLeft { get; init; }

    [JsonPropertyName("uptime")]
    public long Uptime { get; init; }
}
