using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using ErrorOr;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Humans.Domain.Users;
using OpenKoqis.Humans.Domain.Users.Errors;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Shared.Application.Dto;
using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Humans.Infrastructure.Keycloak;

/// <summary>
/// The Humans module's adapter to Keycloak: accounts, credentials and tokens as <see cref="IIdentityProvider"/>, and
/// roles and access pushed onto the module's own client as <see cref="IAccessProjection"/>. Both go through the same
/// realm, client and service-account connection.
/// </summary>
/// <remarks>
/// A Keycloak user maps to an identity whose login is the username when that is a valid login, otherwise the email.
/// Access is projected as client roles of the module's client only: one atomic role per <c>resource:permission</c>
/// and one composite role <c>role-{roleId}</c> per OpenKoqis role.
/// </remarks>
internal sealed class KeycloakApi(
    HttpClient httpClient,
    IOptions<KeycloakOptions> options,
    ILogger<KeycloakApi> logger) : IIdentityProvider, IAccessProjection
{
    private const string RoleNamePrefix = "role-";

    private readonly KeycloakOptions _options = options.Value;

    private string AdminPath => $"admin/realms/{Uri.EscapeDataString(_options.Realm)}";
    private string TokenPath => $"realms/{Uri.EscapeDataString(_options.Realm)}/protocol/openid-connect/token";
    private string LogoutPath => $"realms/{Uri.EscapeDataString(_options.Realm)}/protocol/openid-connect/logout";

    #region IIdentityProvider

    public async Task<Identity?> FindByLogin(Login login, CancellationToken ct = default)
    {
        var byUsername = await GetUsers($"users?username={Uri.EscapeDataString(login.Value)}&exact=true", ct);
        var identity = byUsername.Select(ToIdentity).OfType<Identity>().FirstOrDefault();

        if (identity is not null || login is not Email)
            return identity;

        var byEmail = await GetUsers($"users?email={Uri.EscapeDataString(login.Value)}&exact=true", ct);

        return byEmail.Select(ToIdentity).OfType<Identity>().FirstOrDefault();
    }

    public async Task<Identity?> FindById(string identityId, CancellationToken ct = default)
    {
        using var response = await Send(HttpMethod.Get, $"{AdminPath}/users/{Uri.EscapeDataString(identityId)}", ct: ct);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        var user = await ReadJson<KeycloakUser>(response, ct);

        return ToIdentity(user);
    }

    /// <summary>
    /// Matches the term as a substring of the Keycloak username, which is the login of every identity OpenKoqis
    /// created. Keycloak's broader <c>search</c> parameter would also match first and last names and emails, returning
    /// identities whose login does not contain the term. Users whose login cannot be derived are skipped, so a page
    /// may hold fewer entries than the page size.
    /// </summary>
    public async Task<PaginatedResponseDto<Identity>> SearchByLogin(string term, PaginatedRequestDto pageRequest = default, CancellationToken ct = default)
    {
        var size = pageRequest.PageSize;
        var first = (pageRequest.Page - 1) * size;
        var escaped = Uri.EscapeDataString(term);

        var users = await GetUsers($"users?username={escaped}&first={first}&max={size}&briefRepresentation=true", ct);

        using var countResponse = await Send(HttpMethod.Get, $"{AdminPath}/users/count?username={escaped}", ct: ct);
        var total = await ReadJson<long>(countResponse, ct);

        var identities = users.Select(ToIdentity).OfType<Identity>().ToList();

        return new PaginatedResponseDto<Identity>(identities, (uint)((total + size - 1) / size));
    }

    public async Task<ErrorOr<TokensDto>> RequestTokens(Login login, string password, CancellationToken ct = default)
    {
        using var response = await SendForm(TokenPath, new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["username"] = login.Value,
            ["password"] = password,
        }, ct);

        if (!response.IsSuccessStatusCode)
        {
            if (await IsInvalidGrant(response, ct))
                return IdentityErrors.InvalidCredentials;

            throw await Unexpected(response, ct);
        }

        return await ReadTokens(response, ct);
    }

    public async Task<ErrorOr<TokensDto>> RefreshTokens(string refreshToken, CancellationToken ct = default)
    {
        using var response = await SendForm(TokenPath, new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
        }, ct);

        if (!response.IsSuccessStatusCode)
        {
            if (await IsInvalidGrant(response, ct))
                return IdentityErrors.InvalidRefreshToken;

            throw await Unexpected(response, ct);
        }

        return await ReadTokens(response, ct);
    }

    public async Task<ErrorOr<Success>> RevokeTokens(string refreshToken, CancellationToken ct = default)
    {
        using var response = await SendForm(LogoutPath, new Dictionary<string, string>
        {
            ["refresh_token"] = refreshToken,
        }, ct);

        if (response.IsSuccessStatusCode)
            return Result.Success;

        if (await IsInvalidGrant(response, ct) || response.StatusCode == HttpStatusCode.BadRequest)
            return Result.Success;

        throw await Unexpected(response, ct);
    }

    public async Task<ErrorOr<Identity>> Create(Login login, string password, CancellationToken ct = default)
    {
        var body = new
        {
            username = login.Value,
            email = login is Email ? login.Value : null,
            enabled = true,
            credentials = new[] { new { type = "password", value = password, temporary = false } },
        };

        using var response = await Send(HttpMethod.Post, $"{AdminPath}/users", body, ct);

        if (response.StatusCode == HttpStatusCode.Created)
        {
            var id = response.Headers.Location?.Segments[^1].TrimEnd('/')
                ?? throw new HttpRequestException("Keycloak created the user but returned no Location header.");

            return new Identity(id, login, IsEnabled: true);
        }

        if (response.StatusCode == HttpStatusCode.Conflict)
            return IdentityErrors.AlreadyExists(login);

        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            var reason = await ReadErrorText(response, ct);

            return IsPasswordError(reason)
                ? IdentityErrors.PasswordRejected(reason)
                : IdentityErrors.LoginRejected(login, reason);
        }

        throw await Unexpected(response, ct);
    }

    public async Task<ErrorOr<Success>> SetPassword(string identityId, string password, CancellationToken ct = default)
    {
        var body = new { type = "password", value = password, temporary = false };

        using var response = await Send(
            HttpMethod.Put, $"{AdminPath}/users/{Uri.EscapeDataString(identityId)}/reset-password", body, ct);

        if (response.IsSuccessStatusCode)
            return Result.Success;

        if (response.StatusCode == HttpStatusCode.NotFound)
            return IdentityErrors.NotFoundById(identityId);

        if (response.StatusCode == HttpStatusCode.BadRequest)
            return IdentityErrors.PasswordRejected(await ReadErrorText(response, ct));

        throw await Unexpected(response, ct);
    }

    /// <summary>
    /// Rewrites the user's full representation with the new flag, so that nothing else on the user is reset by the
    /// update.
    /// </summary>
    public async Task<ErrorOr<Success>> SetEnabled(string identityId, bool isEnabled, CancellationToken ct = default)
    {
        var userPath = $"{AdminPath}/users/{Uri.EscapeDataString(identityId)}";

        using var getResponse = await Send(HttpMethod.Get, userPath, ct: ct);

        if (getResponse.StatusCode == HttpStatusCode.NotFound)
            return IdentityErrors.NotFoundById(identityId);

        var user = await ReadJson<JsonObject>(getResponse, ct);
        user["enabled"] = isEnabled;

        using var putResponse = await Send(HttpMethod.Put, userPath, user, ct);

        if (putResponse.StatusCode == HttpStatusCode.NotFound)
            return IdentityErrors.NotFoundById(identityId);

        if (!putResponse.IsSuccessStatusCode)
            throw await Unexpected(putResponse, ct);

        if (isEnabled)
            return Result.Success;

        using var logoutResponse = await Send(HttpMethod.Post, $"{userPath}/logout", ct: ct);

        if (logoutResponse.StatusCode == HttpStatusCode.NotFound)
            return IdentityErrors.NotFoundById(identityId);

        if (!logoutResponse.IsSuccessStatusCode)
            throw await Unexpected(logoutResponse, ct);

        return Result.Success;
    }

    public async Task<ErrorOr<Deleted>> Delete(string identityId, CancellationToken ct = default)
    {
        using var response = await Send(HttpMethod.Delete, $"{AdminPath}/users/{Uri.EscapeDataString(identityId)}", ct: ct);

        if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound)
            return Result.Deleted;

        throw await Unexpected(response, ct);
    }

    #endregion

    #region IAccessProjection

    public async Task<ErrorOr<Success>> RoleChanged(Role role, CancellationToken ct = default)
    {
        var clientPath = ClientPath(await GetClientId(ct));
        var atomicNames = AtomicRoleNames(role.Accesses);
        var compositeName = CompositeRoleName(role.Id);

        var roles = await EnsureRoles(clientPath, [.. atomicNames, compositeName], ct);

        var currentComposites = await GetRoles($"{clientPath}/roles/{Uri.EscapeDataString(compositeName)}/composites", ct);
        var currentNames = currentComposites.Select(r => r.Name).ToHashSet();

        var toAdd = atomicNames.Where(n => !currentNames.Contains(n)).Select(n => roles[n]).ToList();
        var toRemove = currentComposites.Where(r => !atomicNames.Contains(r.Name)).ToList();

        var compositesPath = $"{clientPath}/roles/{Uri.EscapeDataString(compositeName)}/composites";

        await Change(HttpMethod.Post, compositesPath, toAdd, ct);
        await Change(HttpMethod.Delete, compositesPath, toRemove, ct);

        return Result.Success;
    }

    public async Task<ErrorOr<Success>> RoleDeleted(RoleId roleId, CancellationToken ct = default)
    {
        var clientPath = ClientPath(await GetClientId(ct));

        using var response = await Send(
            HttpMethod.Delete, $"{clientPath}/roles/{Uri.EscapeDataString(CompositeRoleName(roleId))}", ct: ct);

        if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound)
            return Result.Success;

        throw await Unexpected(response, ct);
    }

    public async Task<ErrorOr<Success>> UserAccessChanged(User user, Role? role, CancellationToken ct = default)
    {
        if (user.IsRoot)
            return Result.Success;

        if (role?.Id != user.RoleId)
            return UserErrors.RoleMismatch(user.RoleId?.ToString(), role?.Id.ToString());

        if (role is not null)
        {
            var projected = await RoleChanged(role, ct);

            if (projected.IsError)
                return projected;
        }

        var clientId = await GetClientId(ct);
        var clientPath = ClientPath(clientId);
        var wanted = AtomicRoleNames(user.DedicatedAccess);

        if (role is not null)
            wanted.Add(CompositeRoleName(role.Id));

        var roles = await EnsureRoles(clientPath, wanted, ct);

        var mappingsPath = $"{AdminPath}/users/{Uri.EscapeDataString(user.IdentityId)}/role-mappings/clients/{clientId}";

        using var mappingsResponse = await Send(HttpMethod.Get, mappingsPath, ct: ct);
        var current = await ReadJson<List<KeycloakRole>>(mappingsResponse, ct);
        var currentNames = current.Select(r => r.Name).ToHashSet();

        var toAdd = wanted.Where(n => !currentNames.Contains(n)).Select(n => roles[n]).ToList();
        var toRemove = current.Where(r => !wanted.Contains(r.Name)).ToList();

        await Change(HttpMethod.Post, mappingsPath, toAdd, ct);
        await Change(HttpMethod.Delete, mappingsPath, toRemove, ct);

        return Result.Success;
    }

    #endregion

    private static string CompositeRoleName(RoleId roleId) => $"{RoleNamePrefix}{roleId}";

    private static HashSet<string> AtomicRoleNames(IEnumerable<Access> accesses)
        => [.. Access.Split(accesses).Select(a => a.ToString())];

    private static bool IsPasswordError(string reason) => reason.Contains("password", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The identity for <paramref name="user"/>, or <c>null</c> when neither its username nor its email is a valid login.
    /// </summary>
    private Identity? ToIdentity(KeycloakUser user)
    {
        var login = Login.Parse(user.Username);

        if (login.IsError && !string.IsNullOrWhiteSpace(user.Email))
            login = Login.Parse(user.Email);

        if (login.IsError)
        {
            logger.LogWarning(
                "Skipping Keycloak user {IdentityId}: neither its username nor its email is a valid login",
                user.Id);

            return null;
        }

        return new Identity(user.Id, login.Value, user.Enabled);
    }

    private string ClientPath(string clientId) => $"{AdminPath}/clients/{clientId}";

    /// <summary>
    /// The escaped internal id of the module's client.
    /// </summary>
    private async Task<string> GetClientId(CancellationToken ct)
    {
        using var response = await Send(
            HttpMethod.Get, $"{AdminPath}/clients?clientId={Uri.EscapeDataString(_options.ClientId)}", ct: ct);

        var clients = await ReadJson<List<JsonObject>>(response, ct);
        var id = clients.FirstOrDefault(c => c["clientId"]?.GetValue<string>() == _options.ClientId)?["id"]?.GetValue<string>()
            ?? throw new InvalidOperationException(
                $"Keycloak realm '{_options.Realm}' has no client '{_options.ClientId}'.");

        return Uri.EscapeDataString(id);
    }

    /// <summary>
    /// Returns the client roles named <paramref name="names"/>, creating the missing ones.
    /// </summary>
    private async Task<Dictionary<string, KeycloakRole>> EnsureRoles(string clientPath, IEnumerable<string> names, CancellationToken ct)
    {
        var wanted = names.ToHashSet();
        var existing = (await GetRoles($"{clientPath}/roles?first=0&max=100000&briefRepresentation=true", ct))
            .ToDictionary(r => r.Name);

        foreach (var name in wanted.Where(n => !existing.ContainsKey(n)))
        {
            using var create = await Send(HttpMethod.Post, $"{clientPath}/roles", new { name }, ct);

            if (!create.IsSuccessStatusCode && create.StatusCode != HttpStatusCode.Conflict)
                throw await Unexpected(create, ct);

            using var get = await Send(HttpMethod.Get, $"{clientPath}/roles/{Uri.EscapeDataString(name)}", ct: ct);
            existing[name] = await ReadJson<KeycloakRole>(get, ct);
        }

        return existing;
    }

    private async Task<List<KeycloakRole>> GetRoles(string path, CancellationToken ct)
    {
        using var response = await Send(HttpMethod.Get, path, ct: ct);

        return await ReadJson<List<KeycloakRole>>(response, ct);
    }

    private async Task<List<KeycloakUser>> GetUsers(string query, CancellationToken ct)
    {
        using var response = await Send(HttpMethod.Get, $"{AdminPath}/{query}", ct: ct);

        return await ReadJson<List<KeycloakUser>>(response, ct);
    }

    /// <summary>
    /// Posts or deletes <paramref name="roles"/> at <paramref name="path"/>; does nothing when the list is empty.
    /// </summary>
    private async Task Change(HttpMethod method, string path, IReadOnlyCollection<KeycloakRole> roles, CancellationToken ct)
    {
        if (roles.Count == 0)
            return;

        using var response = await Send(method, path, roles, ct);

        if (!response.IsSuccessStatusCode)
            throw await Unexpected(response, ct);
    }

    private async Task<HttpResponseMessage> Send(HttpMethod method, string path, object? body = null, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(method, path);

        if (body is not null)
            request.Content = JsonContent.Create(body, body.GetType(), options: KeycloakJson.Options);

        return await httpClient.SendAsync(request, ct);
    }

    /// <summary>
    /// Posts a form with the client credentials added, as the realm's OIDC endpoints expect.
    /// </summary>
    private async Task<HttpResponseMessage> SendForm(string path, Dictionary<string, string> form, CancellationToken ct)
    {
        form["client_id"] = _options.ClientId;
        form["client_secret"] = _options.ClientSecret;

        return await httpClient.PostAsync(path, new FormUrlEncodedContent(form), ct);
    }

    private async Task<ErrorOr<TokensDto>> ReadTokens(HttpResponseMessage response, CancellationToken ct)
    {
        var tokens = await ReadJson<KeycloakTokenResponse>(response, ct);

        return new TokensDto(
            tokens.AccessToken,
            tokens.RefreshToken ?? throw new HttpRequestException("Keycloak's token response has no refresh token."));
    }

    private async Task<T> ReadJson<T>(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
            throw await Unexpected(response, ct);

        return await response.Content.ReadFromJsonAsync<T>(KeycloakJson.Options, ct)
            ?? throw new HttpRequestException($"Keycloak returned an empty body from {response.RequestMessage?.RequestUri}.");
    }

    /// <summary>
    /// Whether a token endpoint response is Keycloak's <c>invalid_grant</c> error: wrong or unknown credentials, a
    /// disabled user, or an expired, revoked or unknown token.
    /// </summary>
    private async Task<bool> IsInvalidGrant(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.StatusCode is not (HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized))
            return false;

        var error = await TryReadOAuthError(response, ct);

        if (error?.Error != "invalid_grant")
            return false;

        logger.LogInformation("Keycloak rejected a grant: {Description}", error.ErrorDescription);

        return true;
    }

    private static async Task<KeycloakOAuthError?> TryReadOAuthError(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<KeycloakOAuthError>(KeycloakJson.Options, ct);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The human-readable reason in a Keycloak error body, or the raw body when it has none.
    /// </summary>
    private static async Task<string> ReadErrorText(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);

        try
        {
            var json = JsonNode.Parse(body)?.AsObject();
            var text = json?["error_description"] ?? json?["errorMessage"] ?? json?["error"];

            return text?.ToString() ?? body;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return body;
        }
    }

    private async Task<HttpRequestException> Unexpected(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        var request = response.RequestMessage;

        logger.LogError(
            "Keycloak {Method} {Path} failed with {StatusCode}: {Body}",
            request?.Method, request?.RequestUri?.AbsolutePath, (int)response.StatusCode, body);

        return new HttpRequestException(
            $"Keycloak {request?.Method} {request?.RequestUri?.AbsolutePath} failed with {(int)response.StatusCode}: {body}",
            inner: null,
            response.StatusCode);
    }
}
