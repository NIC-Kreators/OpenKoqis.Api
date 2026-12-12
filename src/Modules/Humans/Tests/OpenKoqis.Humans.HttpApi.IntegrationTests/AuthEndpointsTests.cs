using System.Net;

namespace OpenKoqis.Humans.HttpApi.IntegrationTests;

public sealed class AuthEndpointsTests : HumansApiTest
{
    [Test]
    public async Task GetRootStatus_ReturnsFalseBeforeRootCreation_AndTrueAfter()
    {
        await using var host = await StartHostAsync();
        using var client = host.CreateClient();

        using var beforeResponse = await client.GetAsync($"{Api}/auth/root/status");
        await beforeResponse.AssertStatusAsync(HttpStatusCode.OK);
        var beforeBody = await ReadAsync(beforeResponse);
        await Assert.That(beforeBody["isRootConfigured"]!.GetValue<bool>()).IsFalse();

        await host.CreateRootAsync();

        using var afterResponse = await client.GetAsync($"{Api}/auth/root/status");
        await afterResponse.AssertStatusAsync(HttpStatusCode.OK);
        var afterBody = await ReadAsync(afterResponse);
        await Assert.That(afterBody["isRootConfigured"]!.GetValue<bool>()).IsTrue();
    }

    [Test]
    public async Task CreateRoot_WithWrongSetupToken_IsForbidden()
    {
        await using var host = await StartHostAsync();

        using var response = await host.CreateClient().PostAsJsonAsync($"{Api}/auth/root", new
        {
            setupToken = "wrong-token",
            login = Names.UniqueLogin(),
            fullName = "Root Admin",
        });

        await response.AssertProblemAsync(HttpStatusCode.Forbidden, "RootSetup.InvalidToken");
    }

    [Test]
    public async Task CreateRoot_WithSetupToken_ReturnsRootUserAndInvite()
    {
        await using var host = await StartHostAsync();

        var (body, login) = await host.CreateRootAsync();

        await Assert.That(body["user"]!["isRoot"]!.GetValue<bool>()).IsTrue();
        await Assert.That(body["user"]!["login"]!.GetValue<string>()).IsEqualTo(login);
        await Assert.That(body["invite"]!["flowId"]!.GetValue<string>()).IsNotEmpty();
        await Assert.That(body["invite"]!["code"]!.GetValue<string>()).IsNotEmpty();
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
        });

        await response.AssertStatusAsync(HttpStatusCode.Conflict);
    }

    [Test]
    public async Task GetMethods_ReturnsEnabledMethods()
    {
        await using var host = await StartHostAsync();

        using var response = await host.CreateClient().GetAsync($"{Api}/auth/methods");

        await response.AssertStatusAsync(HttpStatusCode.OK);
        var methods = await ReadAsync(response);
        await Assert.That(methods["password"]!.GetValue<bool>()).IsTrue();
        await Assert.That(methods["passkey"]!.GetValue<bool>()).IsTrue();
        await Assert.That(methods["emailCode"]!.GetValue<bool>()).IsTrue();
        await Assert.That(methods["recommendedMethod"]!.GetValue<string>()).IsEqualTo("passkey");
    }

    [Test]
    public async Task Credentials_ShowsStateAndPreventsRemovingLastCredential()
    {
        await using var host = await StartHostAsync();
        var (rootBody, _) = await host.CreateRootAsync();
        var invite = rootBody["invite"]!;

        // Accept invite without configuring any credentials yet
        using var acceptResp = await host.CreateClient().PostAsJsonAsync(
            $"{Api}/auth/invite/accept",
            new
            {
                flowId = invite["flowId"]!.GetValue<string>(),
                code = invite["code"]!.GetValue<string>(),
            });
        await acceptResp.AssertStatusAsync(HttpStatusCode.OK);
        var token = (await ReadAsync(acceptResp))["sessionToken"]!.GetValue<string>();
        using var client = host.CreateClient(token);

        // 0. Before setting any credentials, hasPassword and removal flags are all false
        using var initialCredsResp = await client.GetAsync($"{Api}/auth/credentials");
        await initialCredsResp.AssertStatusAsync(HttpStatusCode.OK);
        var initialCreds = await ReadAsync(initialCredsResp);
        await Assert.That(initialCreds["hasPassword"]!.GetValue<bool>()).IsFalse();
        await Assert.That(initialCreds["passkeys"]!.AsArray().Count).IsEqualTo(0);
        await Assert.That(initialCreds["canRemovePassword"]!.GetValue<bool>()).IsFalse();
        await Assert.That(initialCreds["canRemovePasskey"]!.GetValue<bool>()).IsFalse();

        // Configure a password
        using var setPwResp = await client.PostAsJsonAsync($"{Api}/auth/credentials/password", new { password = Names.Password });
        await setPwResp.AssertStatusAsync(HttpStatusCode.NoContent);

        // 1. Credentials summary reflects password set and no passkeys yet
        using var credsResp = await client.GetAsync($"{Api}/auth/credentials");
        await credsResp.AssertStatusAsync(HttpStatusCode.OK);
        var creds = await ReadAsync(credsResp);
        await Assert.That(creds["hasPassword"]!.GetValue<bool>()).IsTrue();
        await Assert.That(creds["passkeys"]!.AsArray().Count).IsEqualTo(0);
        await Assert.That(creds["canRemovePassword"]!.GetValue<bool>()).IsFalse();
        await Assert.That(creds["canRemovePasskey"]!.GetValue<bool>()).IsFalse();

        // 2. Cannot remove password when it is the only remaining credential
        using var removeLastResp = await client.DeleteAsync($"{Api}/auth/credentials/password");
        await removeLastResp.AssertProblemAsync(HttpStatusCode.Conflict, "AuthFlow.CannotRemoveLastCredential");

        // 3. Removing unknown passkey returns 404
        using var removeUnknownPasskey = await client.DeleteAsync($"{Api}/auth/credentials/passkey/does-not-exist");
        await removeUnknownPasskey.AssertProblemAsync(HttpStatusCode.NotFound, "AuthFlow.CredentialNotFound");
    }

    [Test]
    public async Task SignInWithPassword_ThenMe_WorksWithBearerAndOpaqueCookie()
    {
        await using var host = await StartHostAsync();
        var (rootBody, login) = await host.CreateRootAsync();
        await host.AcceptInviteAndSetPasswordAsync(rootBody["invite"]!, Names.Password);

        using var signInResp = await host.CreateClient().PostAsJsonAsync(
            $"{Api}/auth/sign-in/password",
            new { login, password = Names.Password });
        await signInResp.AssertStatusAsync(HttpStatusCode.OK);

        var session = await ReadAsync(signInResp);
        var bearerToken = session["sessionToken"]!.GetValue<string>();
        var setCookie = signInResp.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("openkoqis_session=", StringComparison.Ordinal));
        var cookiePair = setCookie.Split(';', 2)[0];

        // 1. Bearer authentication (mobile / API)
        using var bearerClient = host.CreateClient(bearerToken);
        using var meBearer = await bearerClient.GetAsync($"{Api}/auth/me");
        await meBearer.AssertStatusAsync(HttpStatusCode.OK);
        var meBody = await ReadAsync(meBearer);
        await Assert.That(meBody["user"]!["login"]!.GetValue<string>()).IsEqualTo(login);
        await Assert.That(meBody["user"]!["isRoot"]!.GetValue<bool>()).IsTrue();

        // 2. Opaque Garnet-backed HttpOnly cookie authentication (web)
        using var cookieClient = host.CreateClient();
        cookieClient.DefaultRequestHeaders.Add("Cookie", cookiePair);
        using var meCookie = await cookieClient.GetAsync($"{Api}/auth/me");
        await meCookie.AssertStatusAsync(HttpStatusCode.OK);
    }

    [Test]
    public async Task SignIn_WithWrongPassword_IsUnauthorized()
    {
        await using var host = await StartHostAsync();
        var (rootBody, login) = await host.CreateRootAsync();
        await host.AcceptInviteAndSetPasswordAsync(rootBody["invite"]!, Names.Password);

        using var response = await host.CreateClient().PostAsJsonAsync(
            $"{Api}/auth/sign-in/password",
            new { login, password = "Wrong-Passw0rd" });

        await response.AssertStatusAsync(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task SignOut_EndsTheSession()
    {
        await using var host = await StartHostAsync();
        var (rootBody, login) = await host.CreateRootAsync();
        await host.AcceptInviteAndSetPasswordAsync(rootBody["invite"]!, Names.Password);

        var sessionToken = (await host.SignInAsync(login, Names.Password))["sessionToken"]!.GetValue<string>();
        using var client = host.CreateClient(sessionToken);

        using var signOut = await client.PostAsync($"{Api}/auth/sign-out", content: null);
        await signOut.AssertStatusAsync(HttpStatusCode.NoContent);

        using var meAfter = await client.GetAsync($"{Api}/auth/me");
        await meAfter.AssertStatusAsync(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task ProtectedEndpoint_WithoutSession_IsUnauthorized()
    {
        await using var host = await StartHostAsync();

        using var response = await host.CreateClient().GetAsync($"{Api}/users");

        await response.AssertStatusAsync(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Me_WithSessionOfUnknownIdentity_IsForbidden()
    {
        await using var host = await StartHostAsync();
        var login = Names.UniqueLogin();
        await Fixture.KratosAdmin.CreateIdentityAsync(login, password: Names.Password);

        var sessionToken = await host.GetKratosSessionTokenAsync(login, Names.Password);
        using var client = host.CreateClient(sessionToken);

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
        });

        await response.AssertStatusAsync(HttpStatusCode.Forbidden);
        await Assert.That(response.Content.Headers.ContentLanguage).Contains("kk");
        var problem = await ReadAsync(response);
        await Assert.That(problem["code"]!.GetValue<string>()).IsEqualTo("RootSetup.InvalidToken");
        await Assert.That(problem["detail"]!.GetValue<string>())
            .IsEqualTo("Бастапқы баптау токені жоқ немесе дұрыс емес.");
    }
}
