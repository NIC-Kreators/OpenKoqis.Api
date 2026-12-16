using System.Buffers;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MQTTnet;

namespace OpenKoqis.Demo.Mqtt;

internal sealed class DemoMqttListenerService(
    IConfiguration configuration,
    IOptions<DemoMqttOptions> options,
    IServiceScopeFactory scopeFactory,
    ILogger<DemoMqttListenerService> logger) : BackgroundService
{
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var cfg = options.Value;
        if (!cfg.Enabled)
        {
            logger.LogInformation("Demo MQTT listener is disabled");
            return;
        }

        var (host, port) = cfg.ResolveEndpoint(configuration);
        var clientOptionsBuilder = new MqttClientOptionsBuilder()
            .WithTcpServer(host, port)
            .WithClientId(cfg.ClientId)
            .WithCleanSession();

        if (!string.IsNullOrWhiteSpace(cfg.Username))
        {
            clientOptionsBuilder.WithCredentials(cfg.Username, cfg.Password);
        }

        var clientOptions = clientOptionsBuilder.Build();
        var subscribeOptions = new MqttClientSubscribeOptionsBuilder()
            .WithTopicFilter(cfg.TopicFilter)
            .Build();

        using var client = new MqttClientFactory().CreateMqttClient();

        client.ApplicationMessageReceivedAsync += async e =>
        {
            var topic = e.ApplicationMessage.Topic;
            var payload = Encoding.UTF8.GetString(e.ApplicationMessage.Payload.ToArray());

            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var ingestor = scope.ServiceProvider.GetRequiredService<DemoTelemetryIngestor>();
                await ingestor.IngestAsync(topic, payload, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error handling MQTT message on topic '{Topic}'", topic);
            }
        };

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!client.IsConnected)
                {
                    logger.LogInformation("Connecting Demo MQTT listener to {Host}:{Port}...", host, port);
                    await client.ConnectAsync(clientOptions, stoppingToken);
                    await client.SubscribeAsync(subscribeOptions, stoppingToken);
                    logger.LogInformation(
                        "Demo MQTT listener connected to {Host}:{Port} and subscribed to '{TopicFilter}'",
                        host,
                        port,
                        cfg.TopicFilter);
                }

                await Task.Delay(ReconnectDelay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Demo MQTT listener failed to connect to {Host}:{Port}; retrying in {DelaySeconds}s",
                    host,
                    port,
                    ReconnectDelay.TotalSeconds);

                try
                {
                    await Task.Delay(ReconnectDelay, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        if (client.IsConnected)
        {
            try
            {
                await client.DisconnectAsync(cancellationToken: CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Error while disconnecting Demo MQTT listener");
            }
        }
    }
}
