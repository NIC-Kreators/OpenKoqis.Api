using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;

/// <summary>
/// Talks to Keycloak as its master administrator, independently of the code under test: sets up the test realm the way
/// an operator would, arranges state the tests start from, and reads state back for assertions.
/// </summary>
public sealed class KeycloakAdmin(HttpClient http, string adminUsername, string adminPassword) : IDisposable
{
    public const string Realm = "openkoqis-tests";
    public const string ClientId = "openkoqis-api";

    /// <summary>
    /// Another application sharing the realm, with a client role of its own.
    /// </summary>
    public const string OtherClientId = "other-service";

    public const string OtherClientRole = "other-role";

    /// <summary>
    /// The password policy of the test realm; passwords shorter than this are rejected.
    /// </summary>
    public const int MinPasswordLength = 8;

    public string ClientSecret { get; } = $"secret-{Guid.NewGuid():N}";

    private string RealmPath => $"admin/realms/{Realm}";

    /// <summary>
    /// Creates the realm with only what OpenKoqis documents as required: one confidential client with direct access
    /// grants and a service account allowed to manage users and the client's roles. The realm also has a password
    /// policy and a second client, standing in for other applications that share it.
    /// </summary>
    public async Task ProvisionRealmAsync()
    {
        await SendAsync(HttpMethod.Post, "admin/realms", new JsonObject
        {
            ["realm"] = Realm,
            ["enabled"] = true,
            ["passwordPolicy"] = $"length({MinPasswordLength})",
        });

        // Keycloak's default user profile requires first and last name, and the Verify Profile required action then
        // blocks the password grant for identities that have neither — which is every identity OpenKoqis creates.
        await DisableRequiredActionAsync("VERIFY_PROFILE");

        var clientUuid = await CreateClientAsync(new JsonObject
        {
            ["clientId"] = ClientId,
            ["publicClient"] = false,
            ["clientAuthenticatorType"] = "client-secret",
            ["secret"] = ClientSecret,
            ["directAccessGrantsEnabled"] = true,
            ["serviceAccountsEnabled"] = true,
            ["standardFlowEnabled"] = false,
            ["protocolMappers"] = new JsonArray(new JsonObject
            {
                ["name"] = "openkoqis-api-audience",
                ["protocol"] = "openid-connect",
                ["protocolMapper"] = "oidc-audience-mapper",
                ["config"] = new JsonObject
                {
                    ["included.client.audience"] = ClientId,
                    ["access.token.claim"] = "true",
                    ["id.token.claim"] = "false",
                    ["introspection.token.claim"] = "true",
                },
            }),
        });

        var serviceAccount = await GetJsonAsync($"{RealmPath}/clients/{clientUuid}/service-account-user");
        var realmManagementUuid = await GetClientUuidAsync("realm-management");

        JsonArray managementRoles = [];

        foreach (var role in (string[])["manage-users", "view-users", "query-users", "query-clients", "view-clients", "manage-clients"])
            managementRoles.Add(await GetJsonAsync($"{RealmPath}/clients/{realmManagementUuid}/roles/{role}"));

        await SendAsync(
            HttpMethod.Post,
            $"{RealmPath}/users/{serviceAccount!["id"]}/role-mappings/clients/{realmManagementUuid}",
            managementRoles);

        var otherClientUuid = await CreateClientAsync(new JsonObject
        {
            ["clientId"] = OtherClientId,
            ["publicClient"] = true,
            ["standardFlowEnabled"] = false,
        });

        await SendAsync(HttpMethod.Post, $"{RealmPath}/clients/{otherClientUuid}/roles", new JsonObject
        {
            ["name"] = OtherClientRole,
        });
    }

    /// <summary>
    /// Creates a user the way another application or an LDAP federation would, bypassing OpenKoqis: any username
    /// Keycloak accepts, with a verified email and first and last names. Returns the user's id.
    /// </summary>
    public async Task<string> CreateForeignUserAsync(string username, string email, string password)
    {
        var userId = await SendAsync(HttpMethod.Post, $"{RealmPath}/users", new JsonObject
        {
            ["username"] = username,
            ["email"] = email,
            ["emailVerified"] = true,
            ["firstName"] = "John",
            ["lastName"] = "Doe",
            ["enabled"] = true,
            ["credentials"] = new JsonArray(new JsonObject
            {
                ["type"] = "password",
                ["value"] = password,
                ["temporary"] = false,
            }),
        });

        return userId!;
    }

    /// <summary>
    /// Returns the Keycloak representation of the user <paramref name="userId"/>; <c>null</c> when there is none.
    /// </summary>
    public Task<JsonNode?> FindUserAsync(string userId) => GetJsonAsync($"{RealmPath}/users/{userId}");

    /// <summary>
    /// Assigns <see cref="OtherClientRole"/> of <see cref="OtherClientId"/> to the user <paramref name="userId"/>.
    /// </summary>
    public async Task AssignOtherClientRoleAsync(string userId)
    {
        var otherClientUuid = await GetClientUuidAsync(OtherClientId);
        var role = await GetJsonAsync($"{RealmPath}/clients/{otherClientUuid}/roles/{OtherClientRole}");

        await SendAsync(
            HttpMethod.Post,
            $"{RealmPath}/users/{userId}/role-mappings/clients/{otherClientUuid}",
            new JsonArray(role));
    }

    /// <summary>
    /// Names of the roles of the client <paramref name="clientId"/> mapped directly to the user <paramref name="userId"/>.
    /// </summary>
    public async Task<IReadOnlySet<string>> GetDirectClientRolesAsync(string userId, string clientId)
    {
        var clientUuid = await GetClientUuidAsync(clientId);
        var roles = await GetJsonAsync($"{RealmPath}/users/{userId}/role-mappings/clients/{clientUuid}");

        return roles!.AsArray().Select(r => r!["name"]!.GetValue<string>()).ToHashSet();
    }

    /// <summary>
    /// Names of all roles defined on the client <paramref name="clientId"/>.
    /// </summary>
    public async Task<IReadOnlySet<string>> GetClientRoleNamesAsync(string clientId)
    {
        var clientUuid = await GetClientUuidAsync(clientId);
        var roles = await GetJsonAsync($"{RealmPath}/clients/{clientUuid}/roles?briefRepresentation=true&max=10000");

        return roles!.AsArray().Select(r => r!["name"]!.GetValue<string>()).ToHashSet();
    }

    public void Dispose() => http.Dispose();

    private async Task DisableRequiredActionAsync(string alias)
    {
        var action = await GetJsonAsync($"{RealmPath}/authentication/required-actions/{alias}");
        action!["enabled"] = false;
        action["defaultAction"] = false;

        await SendAsync(HttpMethod.Put, $"{RealmPath}/authentication/required-actions/{alias}", action);
    }

    private async Task<string> CreateClientAsync(JsonObject client)
        => (await SendAsync(HttpMethod.Post, $"{RealmPath}/clients", client))!;

    private async Task<string> GetClientUuidAsync(string clientId)
    {
        var clients = await GetJsonAsync($"{RealmPath}/clients?clientId={Uri.EscapeDataString(clientId)}");
        return clients!.AsArray().Single()!["id"]!.GetValue<string>();
    }

    private async Task<JsonNode?> GetJsonAsync(string path)
    {
        using var response = await SendRawAsync(HttpMethod.Get, path, body: null);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        await EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<JsonNode>();
    }

    /// <summary>
    /// Sends <paramref name="body"/> and returns the id of the created resource when the response points to one.
    /// </summary>
    private async Task<string?> SendAsync(HttpMethod method, string path, JsonNode body)
    {
        using var response = await SendRawAsync(method, path, body);
        await EnsureSuccessAsync(response);

        return response.Headers.Location?.Segments[^1];
    }

    /// <summary>
    /// Takes a fresh master admin token for every call: they are short-lived, the tests run long, and the token is set
    /// on the request rather than on the shared client so that parallel tests don't race on it.
    /// </summary>
    private async Task<HttpResponseMessage> SendRawAsync(HttpMethod method, string path, JsonNode? body)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Content = body is null ? null : JsonContent.Create(body);

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetAdminTokenAsync());

        return await http.SendAsync(request);
    }

    private async Task<string> GetAdminTokenAsync()
    {
        using var response = await http.PostAsync(
            "realms/master/protocol/openid-connect/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "password",
                ["client_id"] = "admin-cli",
                ["username"] = adminUsername,
                ["password"] = adminPassword,
            }));

        await EnsureSuccessAsync(response);

        var token = await response.Content.ReadFromJsonAsync<JsonNode>();
        return token!["access_token"]!.GetValue<string>();
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
            return;

        var body = await response.Content.ReadAsStringAsync();
        throw new HttpRequestException(
            $"Keycloak admin call {response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} " +
            $"failed with {(int)response.StatusCode}: {body}");
    }
}
