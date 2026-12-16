using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace OpenKoqis.Demo.Mqtt;

internal sealed class DemoMqttOptions
{
    public const string SectionName = "Demo:Mqtt";

    public bool Enabled { get; set; } = true;

    public string? Host { get; set; }

    public int? Port { get; set; }

    public string ClientId { get; set; } = "openkoqis-demo-listener";

    public string? Username { get; set; }

    public string? Password { get; set; }

    public string TopicFilter { get; set; } = "devices/+/telemetry";

    public (string Host, int Port) ResolveEndpoint(IConfiguration configuration)
    {
        if (!string.IsNullOrWhiteSpace(Host))
        {
            return (Host, Port ?? 1883);
        }

        // Aspire injects WithReference(mqttEndpoint) under services:openkoqis-mqtt:mqtt:0
        var aspireEndpoint = configuration["services:openkoqis-mqtt:mqtt:0"];
        if (!string.IsNullOrWhiteSpace(aspireEndpoint) && TryParseEndpoint(aspireEndpoint, out var host, out var port))
        {
            return (host, Port ?? port);
        }

        return ("localhost", Port ?? 1883);
    }

    internal static bool TryParseEndpoint(string raw, out string host, out int port)
    {
        var candidate = raw.Contains("://", StringComparison.Ordinal) ? raw : $"tcp://{raw}";
        if (Uri.TryCreate(candidate, UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.Host))
        {
            host = uri.Host;
            port = uri.Port > 0 ? uri.Port : 1883;
            return true;
        }

        var parts = raw.Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 2 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedPort))
        {
            host = parts[0];
            port = parsedPort;
            return true;
        }

        host = string.Empty;
        port = 1883;
        return false;
    }
}
