using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Humans.Testing;
using OpenKoqis.Shared.HttpApi;
using OpenKoqis.Shared.HttpApi.Versioning;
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
        app.MapApiVersionDiscovery();
        app.MapHumans();

        await app.StartAsync();

        return new HumansApiHost(app, fixture);
    }

    public HttpClient CreateClient(string? bearer = null)
    {
        var client = _app.GetTestClient();

        if (bearer is not null)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearer);

        return client;
    }

    public async Task<(JsonNode Body, string Login)> CreateRootAsync()
    {
        var login = Names.UniqueLogin();

        using var response = await PostRootAsync(new
        {
            setupToken = SetupToken,
            login,
            fullName = "Root Admin",
        });

        response.EnsureSuccessStatusCode();

        return ((await response.Content.ReadFromJsonAsync<JsonNode>())!, login);
    }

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
    /// Accepts an invite JSON node ({ flowId, code }) and configures a password, returning the session token.
    /// </summary>
    public async Task<string> AcceptInviteAndSetPasswordAsync(JsonNode invite, string password)
    {
        using var acceptResp = await CreateClient().PostAsJsonAsync(
            "/api/v1/auth/invite/accept",
            new
            {
                flowId = invite["flowId"]!.GetValue<string>(),
                code = invite["code"]!.GetValue<string>(),
            });
        acceptResp.EnsureSuccessStatusCode();

        var session = (await acceptResp.Content.ReadFromJsonAsync<JsonNode>())!;
        var token = session["sessionToken"]!.GetValue<string>();

        using var setPwClient = CreateClient(token);
        using var setPwResp = await setPwClient.PostAsJsonAsync("/api/v1/auth/credentials/password", new { password });
        setPwResp.EnsureSuccessStatusCode();

        return token;
    }

    public async Task<HttpClient> CreateRootClientAsync()
    {
        var (body, _) = await CreateRootAsync();
        var token = await AcceptInviteAndSetPasswordAsync(body["invite"]!, Names.Password);
        return CreateClient(token);
    }

    public async Task<JsonNode> SignInAsync(string login, string password)
    {
        using var response = await CreateClient().PostAsJsonAsync("/api/v1/auth/sign-in/password", new { login, password });
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<JsonNode>())!;
    }

    public async Task<HttpClient> CreateSignedInClientAsync(string login, string password)
        => CreateClient((await SignInAsync(login, password))["sessionToken"]!.GetValue<string>());

    public Task<string> GetKratosSessionTokenAsync(string login, string password)
        => _fixture.KratosAdmin.SignInWithPasswordAsync(login, password);

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
