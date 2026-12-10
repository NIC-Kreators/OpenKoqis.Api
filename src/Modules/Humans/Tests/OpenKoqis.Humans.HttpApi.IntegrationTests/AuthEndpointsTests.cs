using System.Net;

namespace OpenKoqis.Humans.HttpApi.IntegrationTests;

public sealed class AuthEndpointsTests : HumansApiTest
{
    [Test]
    public async Task CreateRoot_WithWrongSetupToken_IsForbidden()
    {
        await using var host = await StartHostAsync();

        using var response = await host.CreateClient().PostAsJsonAsync($"{Api}/auth/root", new
        {
            setupToken = "wrong-token",
            login = Names.UniqueLogin(),
            fullName = "Root Admin",
            password = Names.Password,
        });

        await response.AssertProblemAsync(HttpStatusCode.Forbidden, "RootSetup.InvalidToken");
    }

    [Test]
    public async Task CreateRoot_WithSetupToken_ReturnsRootUserAndTokens()
    {
        await using var host = await StartHostAsync();

        var (body, login) = await host.CreateRootAsync();

        await Assert.That(body["user"]!["isRoot"]!.GetValue<bool>()).IsTrue();
        await Assert.That(body["user"]!["login"]!.GetValue<string>()).IsEqualTo(login);
        await Assert.That(body["tokens"]!["accessToken"]!.GetValue<string>()).IsNotEmpty();
        await Assert.That(body["tokens"]!["refreshToken"]!.GetValue<string>()).IsNotEmpty();
    }

    [Test]
    public async Task CreateRoot_WhenRootExists_IsConflict()
    {
        await using var host = await StartHostAsync();
        await host.CreateRootAsync();

        using var response = await host.PostRootAsync(new
        {
            setupToken = HumansApiHost.SetupToken,
            login = Names.UniqueLogin(),
            fullName = "Second Root",
            password = Names.Password,
        });

        await response.AssertStatusAsync(HttpStatusCode.Conflict);
    }

    [Test]
    public async Task SignIn_ThenMe_ReturnsTheUser()
    {
        await using var host = await StartHostAsync();
        var (_, login) = await host.CreateRootAsync();

        var tokens = await host.SignInAsync(login, Names.Password);
        using var client = host.CreateClient(tokens["accessToken"]!.GetValue<string>());

        using var response = await client.GetAsync($"{Api}/auth/me");

        await response.AssertStatusAsync(HttpStatusCode.OK);
        var me = await ReadAsync(response);
        await Assert.That(me["user"]!["login"]!.GetValue<string>()).IsEqualTo(login);
        await Assert.That(me["user"]!["isRoot"]!.GetValue<bool>()).IsTrue();
    }

    [Test]
    public async Task SignIn_WithWrongPassword_IsUnauthorized()
    {
        await using var host = await StartHostAsync();
        var (_, login) = await host.CreateRootAsync();

        using var response = await host.CreateClient().PostAsJsonAsync(
            $"{Api}/auth/sign-in",
            new { login, password = "Wrong-Passw0rd" });

        await response.AssertStatusAsync(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Refresh_ReturnsNewTokens()
    {
        await using var host = await StartHostAsync();
        var (_, login) = await host.CreateRootAsync();
        var tokens = await host.SignInAsync(login, Names.Password);

        using var response = await host.CreateClient().PostAsJsonAsync(
            $"{Api}/auth/refresh",
            new { refreshToken = tokens["refreshToken"]!.GetValue<string>() });

        await response.AssertStatusAsync(HttpStatusCode.OK);
        var refreshed = await ReadAsync(response);
        await Assert.That(refreshed["accessToken"]!.GetValue<string>()).IsNotEmpty();
        await Assert.That(refreshed["refreshToken"]!.GetValue<string>()).IsNotEmpty();
    }

    [Test]
    public async Task SignOut_EndsTheSession()
    {
        await using var host = await StartHostAsync();
        var (_, login) = await host.CreateRootAsync();
        var refreshToken = (await host.SignInAsync(login, Names.Password))["refreshToken"]!.GetValue<string>();

        using var signOut = await host.CreateClient().PostAsJsonAsync($"{Api}/auth/sign-out", new { refreshToken });
        await signOut.AssertStatusAsync(HttpStatusCode.NoContent);

        using var refresh = await host.CreateClient().PostAsJsonAsync($"{Api}/auth/refresh", new { refreshToken });
        await refresh.AssertStatusAsync(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task ProtectedEndpoint_WithoutBearer_IsUnauthorized()
    {
        await using var host = await StartHostAsync();

        using var response = await host.CreateClient().GetAsync($"{Api}/users");

        await response.AssertStatusAsync(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Me_WithTokenOfUnknownIdentity_IsForbidden()
    {
        await using var host = await StartHostAsync();
        var username = Names.UniqueLogin();
        await Fixture.KeycloakAdmin.CreateForeignUserAsync(username, Names.UniqueEmail(), Names.Password);

        var accessToken = await host.GetKeycloakAccessTokenAsync(username, Names.Password);
        using var client = host.CreateClient(accessToken);

        using var response = await client.GetAsync($"{Api}/auth/me");

        await response.AssertStatusAsync(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task CreateRoot_WithWrongSetupTokenAndKazakhAcceptLanguage_ReturnsLocalizedProblem()
    {
        await using var host = await StartHostAsync();
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("kk");

        using var response = await client.PostAsJsonAsync($"{Api}/auth/root", new
        {
            setupToken = "wrong-token",
            login = Names.UniqueLogin(),
            fullName = "Root Admin",
            password = Names.Password,
        });

        await response.AssertStatusAsync(HttpStatusCode.Forbidden);
        await Assert.That(response.Content.Headers.ContentLanguage).Contains("kk");
        var problem = await ReadAsync(response);
        await Assert.That(problem["code"]!.GetValue<string>()).IsEqualTo("RootSetup.InvalidToken");
        await Assert.That(problem["detail"]!.GetValue<string>())
            .IsEqualTo("Бастапқы баптау токені жоқ немесе дұрыс емес.");
    }
}
