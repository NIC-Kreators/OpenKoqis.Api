using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenKoqis.Humans.Application;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Infrastructure.Keycloak;
using OpenKoqis.Humans.Infrastructure.Persistence;
using OpenKoqis.Humans.Infrastructure.Persistence.ReadStores;
using OpenKoqis.Humans.Infrastructure.Persistence.Repositories;
using OpenKoqis.Shared.Application.Security;

namespace OpenKoqis.Humans.Infrastructure;

/// <summary>
/// Registration of the Humans module's infrastructure.
/// </summary>
public static class HumansInfrastructureExtensions
{
    public const string DatabaseConnectionStringName = "openkoqis-relational";

    /// <summary>
    /// Registers the Humans database, its repositories and read stores, and the Keycloak-backed identity services.
    /// A missing database connection string fails on the first resolution of the context.
    /// </summary>
    public static IServiceCollection AddHumansInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<HumansDbContext>(options =>
        {
            var connectionString = configuration.GetConnectionString(DatabaseConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    $"Connection string '{DatabaseConnectionStringName}' is not configured.");
            }

            ConfigureDatabase(options, connectionString);
        });

        services.AddScoped<IHumansUnitOfWork, HumansUnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IUserReadStore, UserReadStore>();
        services.AddScoped<IRoleReadStore, RoleReadStore>();
        services.AddScoped<ICallerResolver, HumansCallerResolver>();

        services.AddOptions<HumansOptions>().Bind(configuration.GetSection(HumansOptions.SectionName));
        services.AddOptions<HumansDatabaseOptions>().Bind(configuration.GetSection(HumansDatabaseOptions.SectionName));
        services.AddHostedService<HumansMigrationHostedService>();
        services.AddOptions<KeycloakOptions>()
            .Bind(configuration.GetSection(KeycloakOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<KeycloakServiceToken>();
        services.AddTransient<KeycloakServiceTokenHandler>();
        services.AddHttpClient(KeycloakServiceToken.HttpClientName, ConfigureKeycloakClient);
        services.AddHttpClient<KeycloakApi>(ConfigureKeycloakClient).AddHttpMessageHandler<KeycloakServiceTokenHandler>();
        services.AddTransient<IIdentityProvider>(sp => sp.GetRequiredService<KeycloakApi>());
        services.AddTransient<IAccessProjection>(sp => sp.GetRequiredService<KeycloakApi>());

        return services;
    }

    /// <summary>
    /// Addresses relative request paths under the Keycloak base URL, which may itself carry a path prefix.
    /// </summary>
    private static void ConfigureKeycloakClient(IServiceProvider services, HttpClient http)
    {
        var baseUrl = services.GetRequiredService<IOptions<KeycloakOptions>>().Value.BaseUrl;
        var builder = new UriBuilder(baseUrl) { Path = baseUrl.AbsolutePath.TrimEnd('/') + "/" };

        http.BaseAddress = builder.Uri;
    }

    /// <summary>
    /// Points <paramref name="options"/> at the Humans database with the module's migrations history table and naming
    /// convention; shared by the host and the design-time factory so both build the same model.
    /// </summary>
    internal static void ConfigureDatabase(DbContextOptionsBuilder options, string connectionString)
        => options
            .UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", HumansDbContext.Schema))
            .UseSnakeCaseNamingConvention();
}
