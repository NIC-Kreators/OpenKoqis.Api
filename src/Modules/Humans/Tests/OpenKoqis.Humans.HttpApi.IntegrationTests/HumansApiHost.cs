using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Humans.Testing;
using OpenKoqis.Shared.HttpApi;
using OpenKoqis.Shared.Infrastructure;

namespace OpenKoqis.Humans.HttpApi.IntegrationTests;

/// <summary>
/// The Humans module as the host wires it, served by an in-memory test server on a database of its own.
/// </summary>
public sealed class HumansApiHost : IAsyncDisposable
{
    public const string SetupToken = "integration-test-setup-token";

    private static readonly SemaphoreSlim RootSetupGate = new(1, 1);

    private readonly WebApplication _app;
    private readonly HumansInfrastructureFixture _fixture;

    private HumansApiHost(WebApplication app, HumansInfrastructureFixture fixture)
    {
        _app = app;
        _fixture = fixture;
    }

    public static async Task<HumansApiHost> StartAsync(HumansInfrastructureFixture fixture)
    {
        var config = fixture.BuildConfiguration(await fixture.CreateDatabaseAsync());
        config["Humans:Database:MigrateOnStartup"] = "true";
        config["Humans:RootSetup:Token"] = SetupToken;

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(config);

        builder.Services.AddSharedInfrastructure(builder.Configuration);
        builder.Services.AddSharedHttpApiSettings();
        builder.Services.AddHumans(builder.Configuration);
        builder.Services.AddMediator(o => o.ServiceLifetime = ServiceLifetime.Scoped);

        var app = builder.Build();

        app.UseRequestLocalization();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapHumans();

        await app.StartAsync();

        return new HumansApiHost(app, fixture);
    }

    /// <summary>
    /// Creates a client of the server, sending <paramref name="bearer"/> as the access token when given.
    /// </summary>
    public HttpClient CreateClient(string? bearer = null)
    {
        var client = _app.GetTestClient();

        if (bearer is not null)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearer);

        return client;
    }

    /// <summary>
    /// Creates the root administrator with the setup token and returns the response body and the root's login.
    /// </summary>
    public async Task<(JsonNode Body, string Login)> CreateRootAsync()
    {
        var login = Names.UniqueLogin();

        using var response = await PostRootAsync(new
        {
            setupToken = SetupToken,
            login,
            fullName = "Root Admin",
            password = Names.Password,
        });

        response.EnsureSuccessStatusCode();

        return ((await response.Content.ReadFromJsonAsync<JsonNode>())!, login);
    }

    /// <summary>
    /// Posts <paramref name="body"/> to the root setup endpoint. The endpoint holds a lock in the Garnet instance the
    /// whole test session shares, and a request that finds it held fails with a conflict, so the calls of concurrent
    /// tests are serialized.
    /// </summary>
    public async Task<HttpResponseMessage> PostRootAsync(object body)
    {
        await RootSetupGate.WaitAsync();

        try
        {
            return await CreateClient().PostAsJsonAsync("/api/v1/auth/root", body);
        }
        finally
        {
            RootSetupGate.Release();
        }
    }

    /// <summary>
    /// Creates the root administrator and returns a client carrying its access token.
    /// </summary>
    public async Task<HttpClient> CreateRootClientAsync()
    {
        var (body, _) = await CreateRootAsync();
        return CreateClient(body["tokens"]!["accessToken"]!.GetValue<string>());
    }

    /// <summary>
    /// Signs <paramref name="login"/> in and returns the token pair.
    /// </summary>
    public async Task<JsonNode> SignInAsync(string login, string password)
    {
        using var response = await CreateClient().PostAsJsonAsync("/api/v1/auth/sign-in", new { login, password });

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<JsonNode>())!;
    }

    /// <summary>
    /// Signs <paramref name="login"/> in and returns a client carrying its access token.
    /// </summary>
    public async Task<HttpClient> CreateSignedInClientAsync(string login, string password)
        => CreateClient((await SignInAsync(login, password))["accessToken"]!.GetValue<string>());

    /// <summary>
    /// Obtains an access token straight from Keycloak's token endpoint for any realm user, including those
    /// OpenKoqis does not know.
    /// </summary>
    public async Task<string> GetKeycloakAccessTokenAsync(string username, string password)
    {
        var options = _fixture.KeycloakOptions;

        using var http = new HttpClient();
        using var response = await http.PostAsync(
            new Uri(options.BaseUrl, $"realms/{options.Realm}/protocol/openid-connect/token"),
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "password",
                ["client_id"] = options.ClientId,
                ["client_secret"] = options.ClientSecret,
                ["username"] = username,
                ["password"] = password,
            }));

        response.EnsureSuccessStatusCode();

        var token = await response.Content.ReadFromJsonAsync<JsonNode>();
        return token!["access_token"]!.GetValue<string>();
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
