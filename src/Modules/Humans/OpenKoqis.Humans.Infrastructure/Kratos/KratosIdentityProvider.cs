using System.Net;
using System.Text.Json.Nodes;
using System.Web;
using ErrorOr;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Users.Types;
using OpenKoqis.Shared.Application.Dto;

namespace OpenKoqis.Humans.Infrastructure.Kratos;

/// <summary>
/// <see cref="IIdentityProvider"/> implemented over Ory Kratos's internal Admin API.
/// </summary>
internal sealed class KratosIdentityProvider(IHttpClientFactory httpClientFactory) : IIdentityProvider
{
    public async Task<Identity?> FindByLogin(Login login, CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.AdminClientName);
        var (status, body, _) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Get,
            $"admin/identities?credentials_identifier={Uri.EscapeDataString(login.Value)}",
            ct: ct);

        if (status != 200 || body is not JsonArray arr)
            return null;

        foreach (var item in arr)
        {
            var identity = ParseIdentity(item);
            if (identity is not null && string.Equals(identity.Login.Value, login.Value, StringComparison.OrdinalIgnoreCase))
                return identity;
        }

        // Fallback: Kratos only indexes credentials_identifier when credentials exist;
        // credential-less identities (just invited) may not appear under credentials_identifier.
        return await FindByTraitLoginAsync(client, login, ct);
    }

    public async Task<Identity?> FindById(string identityId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(identityId))
            return null;

        var client = httpClientFactory.CreateClient(KratosHttpHelpers.AdminClientName);
        var (status, body, _) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Get,
            $"admin/identities/{Uri.EscapeDataString(identityId)}",
            ct: ct);

        return status == 200 ? ParseIdentity(body) : null;
    }

    public async Task<PaginatedResponseDto<Identity>> SearchByLogin(
        string term,
        PaginatedRequestDto pageRequest = default,
        CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.AdminClientName);
        var page = (int)Math.Max(1u, pageRequest.Page);
        var pageSize = pageRequest.PageSize > 0 ? (int)pageRequest.PageSize : 20;

        var url = string.IsNullOrWhiteSpace(term)
            ? "admin/identities?per_page=250"
            : $"admin/identities?preview_credentials_identifier_similar={Uri.EscapeDataString(term)}&per_page=250";

        var (status, body, _) = await KratosHttpHelpers.SendJsonAsync(client, HttpMethod.Get, url, ct: ct);

        List<Identity> matches = [];
        if (status == 200 && body is JsonArray arr)
        {
            foreach (var item in arr)
            {
                var identity = ParseIdentity(item);
                if (identity is not null)
                    matches.Add(identity);
            }
        }

        // Also include credential-less identities matching by login trait when searching by term.
        if (!string.IsNullOrWhiteSpace(term))
        {
            var (allStatus, allBody, _) = await KratosHttpHelpers.SendJsonAsync(client, HttpMethod.Get, "admin/identities?per_page=250", ct: ct);
            if (allStatus == 200 && allBody is JsonArray allArr)
            {
                var seen = matches.Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
                foreach (var item in allArr)
                {
                    var identity = ParseIdentity(item);
                    if (identity is not null &&
                        !seen.Contains(identity.Id) &&
                        identity.Login.Value.Contains(term, StringComparison.OrdinalIgnoreCase))
                    {
                        matches.Add(identity);
                        seen.Add(identity.Id);
                    }
                }
            }
        }

        var total = matches.Count;
        var items = matches
            .OrderBy(i => i.Login.Value, StringComparer.OrdinalIgnoreCase)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        return new PaginatedResponseDto<Identity>(items, (uint)total);
    }

    public async Task<ErrorOr<Identity>> Create(Login login, Email? email = null, CancellationToken ct = default)
    {
        var existing = await FindByLogin(login, ct);
        if (existing is not null)
            return IdentityErrors.AlreadyExists(login);

        var client = httpClientFactory.CreateClient(KratosHttpHelpers.AdminClientName);
        var traits = new Dictionary<string, object?> { ["login"] = login.Value };

        var resolvedEmail = email ?? login as Email;
        if (resolvedEmail is not null)
            traits["email"] = resolvedEmail.Value;

        var (status, body, _) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Post,
            "admin/identities",
            new
            {
                schema_id = "default",
                state = "active",
                traits,
            },
            ct: ct);

        if (status == (int)HttpStatusCode.Conflict)
            return IdentityErrors.AlreadyExists(login);

        if (status == (int)HttpStatusCode.BadRequest)
            return IdentityErrors.LoginRejected(login, KratosHttpHelpers.ExtractUiErrorMessage(body) ?? "Invalid identity traits.");

        if (status is not (200 or 201))
            throw new HttpRequestException($"Kratos admin/identities create failed with HTTP {status}: {body}");

        var identity = ParseIdentity(body);
        return identity is not null
            ? identity
            : throw new InvalidOperationException($"Kratos returned an unparseable identity payload: {body}");
    }

    public async Task<ErrorOr<InviteDto>> CreateInvite(string identityId, CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.AdminClientName);
        var (status, body, _) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Post,
            "admin/recovery/code",
            new
            {
                identity_id = identityId,
                expires_in = "24h",
            },
            ct: ct);

        if (status == (int)HttpStatusCode.NotFound)
            return IdentityErrors.NotFoundById(identityId);

        if (status is not (200 or 201))
            throw new HttpRequestException($"Kratos admin/recovery/code failed with HTTP {status}: {body}");

        var code = body?["recovery_code"]?.GetValue<string>();
        var link = body?["recovery_link"]?.GetValue<string>();
        var expiresAtRaw = body?["expires_at"]?.GetValue<string>();

        string? flowId = null;
        if (!string.IsNullOrWhiteSpace(link) && Uri.TryCreate(link, UriKind.Absolute, out var uri))
        {
            flowId = HttpUtility.ParseQueryString(uri.Query)["flow"];
        }

        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(flowId))
            throw new InvalidOperationException($"Kratos admin/recovery/code returned incomplete payload: {body}");

        var expiresAt = DateTimeOffset.TryParse(expiresAtRaw, out var parsed)
            ? parsed
            : DateTimeOffset.UtcNow.AddHours(24);

        return new InviteDto(flowId, code, expiresAt);
    }

    public async Task<ErrorOr<Success>> SetEnabled(string identityId, bool isEnabled, CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.AdminClientName);
        var targetState = isEnabled ? "active" : "inactive";

        var (patchStatus, patchBody, _) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Patch,
            $"admin/identities/{Uri.EscapeDataString(identityId)}",
            new[]
            {
                new { op = "replace", path = "/state", value = targetState },
            },
            ct: ct);

        if (patchStatus == (int)HttpStatusCode.NotFound)
            return IdentityErrors.NotFoundById(identityId);

        if (patchStatus != 200)
            throw new HttpRequestException($"Kratos PATCH admin/identities/{identityId} failed with HTTP {patchStatus}: {patchBody}");

        if (!isEnabled)
        {
            var (revokeStatus, revokeBody, _) = await KratosHttpHelpers.SendJsonAsync(
                client,
                HttpMethod.Delete,
                $"admin/identities/{Uri.EscapeDataString(identityId)}/sessions",
                ct: ct);

            if (revokeStatus is not (204 or 404))
                throw new HttpRequestException($"Kratos DELETE sessions for {identityId} failed with HTTP {revokeStatus}: {revokeBody}");
        }

        return Result.Success;
    }

    public async Task<ErrorOr<Deleted>> Delete(string identityId, CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.AdminClientName);
        var (status, body, _) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Delete,
            $"admin/identities/{Uri.EscapeDataString(identityId)}",
            ct: ct);

        if (status is 204 or 404)
            return Result.Deleted;

        throw new HttpRequestException($"Kratos DELETE admin/identities/{identityId} failed with HTTP {status}: {body}");
    }

    private static async Task<Identity?> FindByTraitLoginAsync(HttpClient client, Login login, CancellationToken ct)
    {
        var (status, body, _) = await KratosHttpHelpers.SendJsonAsync(client, HttpMethod.Get, "admin/identities?per_page=250", ct: ct);
        if (status != 200 || body is not JsonArray arr)
            return null;

        foreach (var item in arr)
        {
            var identity = ParseIdentity(item);
            if (identity is not null && string.Equals(identity.Login.Value, login.Value, StringComparison.OrdinalIgnoreCase))
                return identity;
        }

        return null;
    }

    internal static Identity? ParseIdentity(JsonNode? node)
    {
        var id = node?["id"]?.GetValue<string>();
        var rawLogin = node?["traits"]?["login"]?.GetValue<string>()
            ?? node?["traits"]?["email"]?.GetValue<string>();

        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(rawLogin))
            return null;

        var parsedLogin = Login.Parse(rawLogin);
        if (parsedLogin.IsError)
            return null;

        var state = node?["state"]?.GetValue<string>();
        var isEnabled = !string.Equals(state, "inactive", StringComparison.OrdinalIgnoreCase);

        return new Identity(id, parsedLogin.Value, isEnabled);
    }
}
