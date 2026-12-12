using System.Text;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Networks;
using Npgsql;
using OpenKoqis.Humans.Infrastructure;
using OpenKoqis.Humans.Infrastructure.Kratos;
using OpenKoqis.Shared.Infrastructure;
using Testcontainers.PostgreSql;
using TUnit.Core.Interfaces;

namespace OpenKoqis.Humans.Testing;

/// <summary>
/// Postgres, Ory Kratos, Mailpit and Garnet containers shared by the whole test session. Every test starts its own
/// <see cref="HumansTestHost"/> with a fresh Postgres database; Kratos, Mailpit and Garnet are shared, so tests keep
/// apart through unique logins, role ids, search terms and lock keys.
/// </summary>
public sealed class HumansInfrastructureFixture : IAsyncInitializer, IAsyncDisposable
{
    private const int KratosPublicPort = 4433;
    private const int KratosAdminPort = 4434;
    private const int MailpitSmtpPort = 1025;
    private const int MailpitHttpPort = 8025;
    private const int GarnetPort = 6379;

    private readonly INetwork _network = new NetworkBuilder().Build();

    private readonly PostgreSqlContainer _postgres;
    private readonly IContainer _mailpit;
    private readonly IContainer _garnet;
    private IContainer? _kratos;
    private KratosTestAdmin? _kratosAdmin;

    public HumansInfrastructureFixture()
    {
        _postgres = new PostgreSqlBuilder(ContainerImages.Postgres)
            .WithNetwork(_network)
            .WithNetworkAliases("postgres")
            .Build();

        _mailpit = new ContainerBuilder(ContainerImages.Mailpit)
            .WithNetwork(_network)
            .WithNetworkAliases("mailpit")
            .WithPortBinding(MailpitSmtpPort, assignRandomHostPort: true)
            .WithPortBinding(MailpitHttpPort, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(MailpitHttpPort).ForPath("/api/v1/info")))
            .Build();

        _garnet = new ContainerBuilder(ContainerImages.Garnet)
            .WithPortBinding(GarnetPort, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Ready to accept connections"))
            .Build();
    }

    public KratosTestAdmin KratosAdmin => _kratosAdmin ?? throw new InvalidOperationException("Fixture is not initialized.");

    public KratosOptions KratosOptions
    {
        get
        {
            var kratos = _kratos ?? throw new InvalidOperationException("Fixture is not initialized.");
            return new KratosOptions
            {
                PublicUrl = new Uri($"http://{kratos.Hostname}:{kratos.GetMappedPublicPort(KratosPublicPort)}"),
                AdminUrl = new Uri($"http://{kratos.Hostname}:{kratos.GetMappedPublicPort(KratosAdminPort)}"),
            };
        }
    }

    public string GarnetConnectionString => $"{_garnet.Hostname}:{_garnet.GetMappedPublicPort(GarnetPort)}";

    [Obsolete]
    public async Task InitializeAsync()
    {
        await _network.CreateAsync();
        await Task.WhenAll(_postgres.StartAsync(), _mailpit.StartAsync(), _garnet.StartAsync());

        // Create dedicated 'kratos' database inside the shared Postgres container.
        await using (var connection = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await connection.OpenAsync();
            await using var cmd = new NpgsqlCommand("CREATE DATABASE \"kratos\"", connection);
            await cmd.ExecuteNonQueryAsync();
        }

        var pgBuilder = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString());
        var kratosDsn = $"postgres://{pgBuilder.Username}:{pgBuilder.Password}@postgres:5432/kratos?sslmode=disable";

        var kratosConfigBytes = Encoding.UTF8.GetBytes(KratosTestConfigYaml);
        var identitySchemaBytes = Encoding.UTF8.GetBytes(IdentitySchemaJson);

        await using (var migrate = new ContainerBuilder(ContainerImages.Kratos)
            .WithNetwork(_network)
            .WithResourceMapping(kratosConfigBytes, "/etc/config/kratos/kratos.yml")
            .WithResourceMapping(identitySchemaBytes, "/etc/config/kratos/identity.schema.json")
            .WithEnvironment("DSN", kratosDsn)
            .WithCommand("-c", "/etc/config/kratos/kratos.yml", "migrate", "sql", "-e", "--yes")
            .Build())
        {
            await migrate.StartAsync();
            var exitCode = await migrate.GetExitCodeAsync();
            if (exitCode != 0)
                throw new InvalidOperationException($"Kratos SQL migration failed with exit code {exitCode}.");
        }

        _kratos = new ContainerBuilder(ContainerImages.Kratos)
            .WithNetwork(_network)
            .WithNetworkAliases("kratos")
            .WithResourceMapping(kratosConfigBytes, "/etc/config/kratos/kratos.yml")
            .WithResourceMapping(identitySchemaBytes, "/etc/config/kratos/identity.schema.json")
            .WithEnvironment("DSN", kratosDsn)
            .WithPortBinding(KratosPublicPort, assignRandomHostPort: true)
            .WithPortBinding(KratosAdminPort, assignRandomHostPort: true)
            .WithCommand("serve", "-c", "/etc/config/kratos/kratos.yml", "--dev", "--watch-courier")
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(KratosPublicPort).ForPath("/health/ready")))
            .Build();

        await _kratos.StartAsync();

        var mailpitUrl = new Uri($"http://{_mailpit.Hostname}:{_mailpit.GetMappedPublicPort(MailpitHttpPort)}");
        _kratosAdmin = new KratosTestAdmin(KratosOptions.PublicUrl, KratosOptions.AdminUrl, mailpitUrl);
    }

    public async Task<HumansTestHost> StartHostAsync(Action<IDictionary<string, string?>>? configure = null)
    {
        var configuration = BuildConfiguration(await CreateDatabaseAsync());

        configure?.Invoke(configuration);

        return await HumansTestHost.StartAsync(configuration);
    }

    public async Task<string> CreateDatabaseAsync()
    {
        var databaseName = $"test_{Guid.NewGuid():N}";

        await using (var connection = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        return new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString())
        {
            Database = databaseName,
            Pooling = false,
        }.ConnectionString;
    }

    public Dictionary<string, string?> BuildConfiguration(string databaseConnectionString)
    {
        var options = KratosOptions;

        return new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{HumansInfrastructureExtensions.DatabaseConnectionStringName}"] = databaseConnectionString,
            [$"ConnectionStrings:{SharedInfrastructureExtensions.CacheConnectionStringName}"] = GarnetConnectionString,
            ["Humans:IsIdentityCreationAllowed"] = "true",
            [$"{KratosOptions.SectionName}:PublicUrl"] = options.PublicUrl.ToString(),
            [$"{KratosOptions.SectionName}:AdminUrl"] = options.AdminUrl.ToString(),
        };
    }

    public async ValueTask DisposeAsync()
    {
        _kratosAdmin?.Dispose();

        if (_kratos is not null)
            await _kratos.DisposeAsync();

        await _postgres.DisposeAsync();
        await _mailpit.DisposeAsync();
        await _garnet.DisposeAsync();
        await _network.DisposeAsync();
    }

    private const string KratosTestConfigYaml = """
        version: v1.3.1
        dsn: memory
        serve:
          public:
            base_url: http://localhost:8080/
            cors:
              enabled: false
          admin:
            base_url: http://127.0.0.1:4434/
        selfservice:
          default_browser_return_url: http://localhost:8080/
          allowed_return_urls:
            - http://localhost:8080
            - http://localhost:8080/
            - http://localhost:8080/api/v1/auth/oidc/complete
          methods:
            password:
              enabled: true
              config:
                haveibeenpwned_enabled: false
                min_password_length: 8
            passkey:
              enabled: true
              config:
                rp:
                  display_name: OpenKoqis Test
                  id: localhost
                  origins:
                    - http://localhost:8080
            code:
              enabled: true
              passwordless_enabled: true
              config:
                lifespan: 15m
            oidc:
              enabled: false
            link:
              enabled: false
            totp:
              enabled: false
            lookup_secret:
              enabled: false
            webauthn:
              enabled: false
          flows:
            error:
              ui_url: http://localhost:8080/auth/error
            settings:
              ui_url: http://localhost:8080/auth/settings
              privileged_session_max_age: 15m
              required_aal: aal1
            recovery:
              enabled: true
              ui_url: http://localhost:8080/auth/invite
              use: code
              lifespan: 24h
            verification:
              enabled: false
            logout:
              after:
                default_browser_return_url: http://localhost:8080/
            login:
              ui_url: http://localhost:8080/auth/login
              lifespan: 15m
            registration:
              ui_url: http://localhost:8080/auth/register
              lifespan: 15m
        log:
          level: warning
          format: text
        secrets:
          cookie:
            - test-cookie-secret-please-change-me-32bytes
          cipher:
            - 32-LONG-SECRET-NOT-SECURE-AT-ALL
        ciphers:
          algorithm: xchacha20-poly1305
        hashers:
          algorithm: bcrypt
          bcrypt:
            cost: 4
        identity:
          default_schema_id: default
          schemas:
            - id: default
              url: file:///etc/config/kratos/identity.schema.json
        courier:
          smtp:
            connection_uri: smtp://mailpit:1025/?disable_starttls=true
            from_address: no-reply@openkoqis.test
            from_name: OpenKoqis Test
        session:
          lifespan: 1h
          whoami:
            required_aal: aal1
        """;

    private const string IdentitySchemaJson = """
        {
          "$id": "https://openkoqis.local/schemas/identity.schema.json",
          "$schema": "http://json-schema.org/draft-07/schema#",
          "title": "Human",
          "type": "object",
          "properties": {
            "traits": {
              "type": "object",
              "properties": {
                "login": {
                  "type": "string",
                  "minLength": 3,
                  "maxLength": 254,
                  "title": "Login",
                  "ory.sh/kratos": {
                    "credentials": {
                      "password": { "identifier": true },
                      "passkey": { "display_name": true }
                    }
                  }
                },
                "email": {
                  "type": "string",
                  "format": "email",
                  "title": "Email",
                  "ory.sh/kratos": {
                    "credentials": {
                      "code": { "identifier": true, "via": "email" }
                    },
                    "recovery": { "via": "email" },
                    "verification": { "via": "email" }
                  }
                }
              },
              "required": ["login"],
              "additionalProperties": false
            }
          }
        }
        """;
}
