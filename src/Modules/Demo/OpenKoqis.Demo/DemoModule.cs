using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Demo.Endpoints;
using OpenKoqis.Demo.Mqtt;
using OpenKoqis.Demo.Persistence;
using OpenKoqis.Shared.HttpApi.Routing;

namespace OpenKoqis.Demo;

/// <summary>
/// Entry point of the single-layer Demo module: service registration and endpoint mapping.
/// </summary>
public static class DemoModule
{
    public const string DatabaseConnectionStringName = "openkoqis-relational";

    /// <summary>
    /// Registers the Demo Postgres DbContext, startup migrations, and MQTT telemetry listener.
    /// </summary>
    public static IServiceCollection AddDemo(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddDbContext<DemoDbContext>(options =>
        {
            var connectionString = configuration.GetConnectionString(DatabaseConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    $"Connection string '{DatabaseConnectionStringName}' is not configured.");
            }

            ConfigureDatabase(options, connectionString);
        });

        services.AddOptions<DemoDatabaseOptions>().Bind(configuration.GetSection(DemoDatabaseOptions.SectionName));
        services.AddHostedService<DemoMigrationHostedService>();

        services.AddOptions<DemoMqttOptions>().Bind(configuration.GetSection(DemoMqttOptions.SectionName));
        services.AddScoped<DemoTelemetryIngestor>();
        services.AddHostedService<DemoMqttListenerService>();

        return services;
    }

    /// <summary>
    /// Maps the Demo endpoints under <c>/api/v1/demo</c>.
    /// </summary>
    public static IEndpointRouteBuilder MapDemo(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapApiV1().MapDemoEndpoints();
        return endpoints;
    }

    internal static void ConfigureDatabase(DbContextOptionsBuilder options, string connectionString)
        => options
            .UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", DemoDbContext.Schema))
            .UseSnakeCaseNamingConvention();
}
