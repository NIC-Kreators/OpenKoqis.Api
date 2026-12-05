using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Npgsql;
using OpenKoqis.Humans.Infrastructure.Keycloak;
using Testcontainers.Keycloak;
using Testcontainers.PostgreSql;
using TUnit.Core.Interfaces;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;

/// <summary>
/// Postgres, Keycloak and Garnet containers shared by the whole test session. Every test starts its own
/// <see cref="HumansTestHost"/> with a fresh database; Keycloak and Garnet are shared, so tests keep apart through
/// unique logins, role ids, search terms and lock keys.
/// </summary>
public sealed class HumansInfrastructureFixture : IAsyncInitializer, IAsyncDisposable
{
    private const string KeycloakAdminUsername = "admin";
    private const string KeycloakAdminPassword = "admin";
    private const int GarnetPort = 6379;

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder(ContainerImages.Postgres).Build();

    private readonly KeycloakContainer _keycloak = new KeycloakBuilder(ContainerImages.Keycloak)
        .WithUsername(KeycloakAdminUsername)
        .WithPassword(KeycloakAdminPassword)
        .Build();

    private readonly IContainer _garnet = new ContainerBuilder(ContainerImages.Garnet)
        .WithPortBinding(GarnetPort, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Ready to accept connections"))
        .Build();

    private KeycloakAdmin? _keycloakAdmin;

    /// <summary>
    /// Keycloak's master administrator, for arranging and asserting state without going through the code under test.
    /// </summary>
    public KeycloakAdmin KeycloakAdmin => _keycloakAdmin ?? throw new InvalidOperationException("Fixture is not initialized.");

    /// <summary>
    /// The settings an operator gives OpenKoqis for the provisioned test realm.
    /// </summary>
    public KeycloakOptions KeycloakOptions => new()
    {
        BaseUrl = new Uri(_keycloak.GetBaseAddress()),
        Realm = KeycloakAdmin.Realm,
        ClientId = KeycloakAdmin.ClientId,
        ClientSecret = KeycloakAdmin.ClientSecret,
    };

    public string GarnetConnectionString => $"{_garnet.Hostname}:{_garnet.GetMappedPublicPort(GarnetPort)}";

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _keycloak.StartAsync(), _garnet.StartAsync());

        _keycloakAdmin = new KeycloakAdmin(
            new HttpClient { BaseAddress = new Uri(_keycloak.GetBaseAddress()) },
            KeycloakAdminUsername,
            KeycloakAdminPassword);

        await _keycloakAdmin.ProvisionRealmAsync();
    }

    /// <summary>
    /// Creates an empty database for one test and starts a host on it. <paramref name="configure"/> overrides
    /// configuration keys, e.g. <c>Humans:IsIdentityCreationAllowed</c>.
    /// </summary>
    public async Task<HumansTestHost> StartHostAsync(Action<IDictionary<string, string?>>? configure = null)
    {
        var databaseName = $"test_{Guid.NewGuid():N}";

        await using (var connection = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        // Every test has its own database, so a connection pool would never be reused: it would only keep idle
        // connections open after the test and exhaust the server's connection limit across the session.
        var databaseConnectionString = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString())
        {
            Database = databaseName,
            Pooling = false,
        }.ConnectionString;

        var options = KeycloakOptions;

        var configuration = new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{HumansInfrastructureExtensions.DatabaseConnectionStringName}"] = databaseConnectionString,
            [$"ConnectionStrings:{Shared.Infrastructure.SharedInfrastructureExtensions.CacheConnectionStringName}"] = GarnetConnectionString,
            ["Humans:IsIdentityCreationAllowed"] = "true",
            [$"{KeycloakOptions.SectionName}:BaseUrl"] = options.BaseUrl.ToString(),
            [$"{KeycloakOptions.SectionName}:Realm"] = options.Realm,
            [$"{KeycloakOptions.SectionName}:ClientId"] = options.ClientId,
            [$"{KeycloakOptions.SectionName}:ClientSecret"] = options.ClientSecret,
        };

        configure?.Invoke(configuration);

        return await HumansTestHost.StartAsync(configuration);
    }

    public async ValueTask DisposeAsync()
    {
        _keycloakAdmin?.Dispose();

        await _postgres.DisposeAsync();
        await _keycloak.DisposeAsync();
        await _garnet.DisposeAsync();
    }
}
