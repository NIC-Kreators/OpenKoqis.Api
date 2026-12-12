using System.Text.Json.Nodes;
using ErrorOr;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Users.Types;

namespace OpenKoqis.Humans.Infrastructure.Kratos;

/// <summary>
/// <see cref="IAuthFlowProvider"/> implemented over Ory Kratos's internal Public API.
/// Uses native API flows wherever Kratos supports them, and drives Kratos browser JSON flows
/// server-side (holding CSRF/cookie state in Garnet) for passkeys and admin recovery flows.
/// </summary>
internal sealed class KratosAuthFlowProvider(
    IHttpClientFactory httpClientFactory,
    GarnetFlowStateStore flowStateStore) : IAuthFlowProvider
{
    public async Task<ErrorOr<AuthMethodsDto>> GetMethods(CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);
        var (apiStatus, apiBody, _) = await KratosHttpHelpers.SendJsonAsync(client, HttpMethod.Get, "self-service/login/api", ct: ct);
        if (apiStatus != 200 || apiBody is null)
            return AuthFlowErrors.FlowRejected(KratosHttpHelpers.ExtractUiErrorMessage(apiBody) ?? "Unable to initialize login flow.");

        // Kratos v1.3.1 omits passkey from /login/api and exposes it on /login/browser (JSON).
        var (browserStatus, browserBody, _) = await KratosHttpHelpers.SendJsonAsync(client, HttpMethod.Get, "self-service/login/browser", ct: ct);

        var apiGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var browserGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<OidcProviderDto> oidcProviders = [];

        foreach (var node in apiBody["ui"]?["nodes"]?.AsArray() ?? [])
        {
            var group = node?["group"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(group))
                apiGroups.Add(group);

            if (string.Equals(group, "oidc", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(node?["attributes"]?["name"]?.GetValue<string>(), "provider", StringComparison.OrdinalIgnoreCase))
            {
                var id = node?["attributes"]?["value"]?.GetValue<string>();
                var label = node?["meta"]?["label"]?["text"]?.GetValue<string>() ?? id;
                if (!string.IsNullOrWhiteSpace(id))
                    oidcProviders.Add(new OidcProviderDto(id, label!));
            }
        }

        if (browserStatus == 200 && browserBody is not null)
        {
            foreach (var node in browserBody["ui"]?["nodes"]?.AsArray() ?? [])
            {
                var group = node?["group"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(group))
                    browserGroups.Add(group);
            }
        }

        return new AuthMethodsDto(
            Password: apiGroups.Contains("password"),
            Passkey: apiGroups.Contains("passkey") || browserGroups.Contains("passkey"),
            EmailCode: apiGroups.Contains("code"),
            OidcProviders: oidcProviders);
    }

    public async Task<ErrorOr<AuthSessionDto>> SignInWithPassword(Login login, string password, CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);
        var (initStatus, initBody, _) = await KratosHttpHelpers.SendJsonAsync(client, HttpMethod.Get, "self-service/login/api", ct: ct);
        if (initStatus != 200 || initBody?["id"]?.GetValue<string>() is not { Length: > 0 } flowId)
            return AuthFlowErrors.InvalidFlow;

        var (status, body, _) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Post,
            $"self-service/login?flow={Uri.EscapeDataString(flowId)}",
            new
            {
                method = "password",
                identifier = login.Value,
                password,
            },
            ct: ct);

        if (status == 200 &&
            body?["session_token"]?.GetValue<string>() is { Length: > 0 } token &&
            body["session"]?["identity"]?["id"]?.GetValue<string>() is { Length: > 0 } identityId)
        {
            return new AuthSessionDto(identityId, token);
        }

        if (status is 400 or 401)
            return IdentityErrors.InvalidCredentials;

        return AuthFlowErrors.FlowRejected(KratosHttpHelpers.ExtractUiErrorMessage(body) ?? "Password sign-in failed.");
    }

    public async Task<ErrorOr<PasskeyChallengeDto>> StartPasskeySignIn(CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);
        var (status, body, resp) = await KratosHttpHelpers.SendJsonAsync(client, HttpMethod.Get, "self-service/login/browser", ct: ct);
        if (status != 200 || body?["id"]?.GetValue<string>() is not { Length: > 0 } flowId)
            return AuthFlowErrors.InvalidFlow;

        string? challengeJson = null;
        foreach (var node in body["ui"]?["nodes"]?.AsArray() ?? [])
        {
            if (string.Equals(node?["attributes"]?["name"]?.GetValue<string>(), "passkey_challenge", StringComparison.OrdinalIgnoreCase))
            {
                challengeJson = node?["attributes"]?["value"]?.GetValue<string>();
                break;
            }
        }

        if (string.IsNullOrWhiteSpace(challengeJson))
            return AuthFlowErrors.MethodDisabled("passkey");

        var csrf = KratosHttpHelpers.ExtractCsrfToken(body) ?? string.Empty;
        var cookies = KratosHttpHelpers.ExtractCookieHeader(resp);
        await flowStateStore.SaveBrowserFlowAsync(flowId, new BrowserFlowState(csrf, cookies));

        return new PasskeyChallengeDto(flowId, challengeJson);
    }

    public async Task<ErrorOr<AuthSessionDto>> FinishPasskeySignIn(string flowId, string credentialJson, CancellationToken ct = default)
    {
        var flowState = await flowStateStore.TakeBrowserFlowAsync(flowId);
        if (flowState is null)
            return AuthFlowErrors.InvalidFlow;

        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);
        var (status, body, resp) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Post,
            $"self-service/login?flow={Uri.EscapeDataString(flowId)}",
            new
            {
                method = "passkey",
                csrf_token = flowState.CsrfToken,
                passkey_login = credentialJson,
            },
            cookieHeader: flowState.CookieHeader,
            ct: ct);

        if (status == 200)
        {
            var identityId = body?["session"]?["identity"]?["id"]?.GetValue<string>();
            var credential = body?["session_token"]?.GetValue<string>()
                ?? KratosHttpHelpers.ExtractKratosSessionCookie(resp);

            if (!string.IsNullOrWhiteSpace(identityId) && !string.IsNullOrWhiteSpace(credential))
                return new AuthSessionDto(identityId, credential);
        }

        return IdentityErrors.InvalidCredentials;
    }

    public async Task<ErrorOr<EmailCodeChallengeDto>> StartEmailCodeSignIn(Login login, CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);
        var (initStatus, initBody, _) = await KratosHttpHelpers.SendJsonAsync(client, HttpMethod.Get, "self-service/login/api", ct: ct);
        if (initStatus != 200 || initBody?["id"]?.GetValue<string>() is not { Length: > 0 } flowId)
            return AuthFlowErrors.InvalidFlow;

        var (status, body, _) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Post,
            $"self-service/login?flow={Uri.EscapeDataString(flowId)}",
            new
            {
                method = "code",
                identifier = login.Value,
            },
            ct: ct);

        if (status is 200 or 400)
            return new EmailCodeChallengeDto(flowId);

        return AuthFlowErrors.FlowRejected(KratosHttpHelpers.ExtractUiErrorMessage(body) ?? "Unable to send sign-in code.");
    }

    public async Task<ErrorOr<AuthSessionDto>> FinishEmailCodeSignIn(string flowId, Login login, string code, CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);
        var (status, body, _) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Post,
            $"self-service/login?flow={Uri.EscapeDataString(flowId)}",
            new
            {
                method = "code",
                identifier = login.Value,
                code,
            },
            ct: ct);

        if (status == 200 &&
            body?["session_token"]?.GetValue<string>() is { Length: > 0 } token &&
            body["session"]?["identity"]?["id"]?.GetValue<string>() is { Length: > 0 } identityId)
        {
            return new AuthSessionDto(identityId, token);
        }

        return AuthFlowErrors.InvalidCode;
    }

    public async Task<ErrorOr<OidcStartDto>> StartOidcSignIn(string providerId, Uri returnTo, CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);
        var encodedReturnTo = Uri.EscapeDataString(returnTo.AbsoluteUri);
        var (initStatus, initBody, _) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Get,
            $"self-service/login/api?return_session_token_exchange_code=true&return_to={encodedReturnTo}",
            ct: ct);

        if (initStatus != 200 ||
            initBody?["id"]?.GetValue<string>() is not { Length: > 0 } flowId ||
            initBody["session_token_exchange_code"]?.GetValue<string>() is not { Length: > 0 } initCode)
        {
            return AuthFlowErrors.InvalidFlow;
        }

        var (submitStatus, submitBody, submitResp) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Post,
            $"self-service/login?flow={Uri.EscapeDataString(flowId)}",
            new
            {
                method = "oidc",
                provider = providerId,
            },
            ct: ct);

        var redirectStr = submitBody?["redirect_browser_to"]?.GetValue<string>();
        if (submitStatus != 422 || !Uri.TryCreate(redirectStr, UriKind.Absolute, out var redirectUri))
            return AuthFlowErrors.FlowRejected(KratosHttpHelpers.ExtractUiErrorMessage(submitBody) ?? "OIDC sign-in could not be started.");

        var stateId = await flowStateStore.SaveOidcInitCodeAsync(initCode);
        var setCookies = KratosHttpHelpers.ExtractSetCookieHeaders(submitResp);

        return new OidcStartDto(redirectUri, stateId, setCookies);
    }

    public async Task<ErrorOr<AuthSessionDto>> CompleteOidcSignIn(string stateId, string returnToCode, CancellationToken ct = default)
    {
        var initCode = await flowStateStore.TakeOidcInitCodeAsync(stateId);
        if (string.IsNullOrWhiteSpace(initCode))
            return AuthFlowErrors.OidcStateInvalid;

        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);
        var (status, body, _) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Get,
            $"sessions/token-exchange?init_code={Uri.EscapeDataString(initCode)}&return_to_code={Uri.EscapeDataString(returnToCode)}",
            ct: ct);

        if (status == 200 &&
            body?["session_token"]?.GetValue<string>() is { Length: > 0 } token &&
            body["session"]?["identity"]?["id"]?.GetValue<string>() is { Length: > 0 } identityId)
        {
            return new AuthSessionDto(identityId, token);
        }

        return AuthFlowErrors.OidcStateInvalid;
    }

    public async Task<ErrorOr<AuthSessionDto>> SignInWithOidcIdToken(
        string providerId,
        string idToken,
        string? nonce = null,
        CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);
        var (initStatus, initBody, _) = await KratosHttpHelpers.SendJsonAsync(client, HttpMethod.Get, "self-service/login/api", ct: ct);
        if (initStatus != 200 || initBody?["id"]?.GetValue<string>() is not { Length: > 0 } flowId)
            return AuthFlowErrors.InvalidFlow;

        var (status, body, _) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Post,
            $"self-service/login?flow={Uri.EscapeDataString(flowId)}",
            new
            {
                method = "oidc",
                provider = providerId,
                id_token = idToken,
                id_token_nonce = nonce,
            },
            ct: ct);

        if (status == 200 &&
            body?["session_token"]?.GetValue<string>() is { Length: > 0 } token &&
            body["session"]?["identity"]?["id"]?.GetValue<string>() is { Length: > 0 } identityId)
        {
            return new AuthSessionDto(identityId, token);
        }

        return AuthFlowErrors.FlowRejected(KratosHttpHelpers.ExtractUiErrorMessage(body) ?? "OIDC ID token sign-in failed.");
    }

    public async Task<ErrorOr<AuthSessionDto>> AcceptInvite(string flowId, string code, CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);
        var (getStatus, getBody, getResp) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Get,
            $"self-service/recovery/flows?id={Uri.EscapeDataString(flowId)}",
            ct: ct);

        if (getStatus != 200 || getBody is null)
            return AuthFlowErrors.InvalidFlow;

        var csrf = KratosHttpHelpers.ExtractCsrfToken(getBody);
        var cookieHeader = KratosHttpHelpers.ExtractCookieHeader(getResp);

        object payload = string.IsNullOrWhiteSpace(csrf)
            ? new { method = "code", code }
            : new { method = "code", code, csrf_token = csrf };

        var (submitStatus, submitBody, submitResp) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Post,
            $"self-service/recovery?flow={Uri.EscapeDataString(flowId)}",
            payload,
            cookieHeader: cookieHeader,
            ct: ct);

        string? credential = submitBody?["session_token"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(credential) && submitBody?["continue_with"] is JsonArray continueWith)
        {
            foreach (var item in continueWith)
            {
                if (string.Equals(item?["action"]?.GetValue<string>(), "set_ory_session_token", StringComparison.OrdinalIgnoreCase))
                {
                    credential = item?["ory_session_token"]?.GetValue<string>();
                    break;
                }
            }
        }

        credential ??= KratosHttpHelpers.ExtractKratosSessionCookie(submitResp);

        if (string.IsNullOrWhiteSpace(credential))
        {
            return submitStatus is 400 or 401
                ? AuthFlowErrors.InvalidCode
                : AuthFlowErrors.FlowRejected(KratosHttpHelpers.ExtractUiErrorMessage(submitBody) ?? "Invite acceptance failed.");
        }

        var validated = await ValidateSession(credential, ct);
        if (validated.IsError)
            return validated.Errors;

        return new AuthSessionDto(validated.Value, credential);
    }

    public async Task<ErrorOr<Success>> SetPassword(string sessionCredential, string password, CancellationToken ct = default)
    {
        var (sessionToken, sessionCookie) = KratosHttpHelpers.SplitCredential(sessionCredential);
        var isBrowser = sessionCookie is not null;
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);

        var initUrl = isBrowser ? "self-service/settings/browser" : "self-service/settings/api";
        var (initStatus, initBody, initResp) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Get,
            initUrl,
            sessionToken: sessionToken,
            cookieHeader: sessionCookie,
            ct: ct);

        if (initStatus == 401)
            return AuthFlowErrors.InvalidSession;

        if (initStatus != 200 || initBody?["id"]?.GetValue<string>() is not { Length: > 0 } flowId)
            return AuthFlowErrors.InvalidFlow;

        var csrf = isBrowser ? KratosHttpHelpers.ExtractCsrfToken(initBody) : null;
        var combinedCookies = isBrowser
            ? CombineCookies(sessionCookie, KratosHttpHelpers.ExtractCookieHeader(initResp))
            : null;

        object payload = isBrowser
            ? new { method = "password", password, csrf_token = csrf }
            : new { method = "password", password };

        var (submitStatus, submitBody, _) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Post,
            $"self-service/settings?flow={Uri.EscapeDataString(flowId)}",
            payload,
            sessionToken: sessionToken,
            cookieHeader: combinedCookies,
            ct: ct);

        if (submitStatus == 200 && string.Equals(submitBody?["state"]?.GetValue<string>(), "success", StringComparison.OrdinalIgnoreCase))
            return Result.Success;

        if (submitStatus == 401)
            return AuthFlowErrors.InvalidSession;

        return IdentityErrors.PasswordRejected(KratosHttpHelpers.ExtractUiErrorMessage(submitBody) ?? "Password rejected by identity provider.");
    }

    public async Task<ErrorOr<PasskeyChallengeDto>> StartPasskeyRegistration(string sessionCredential, CancellationToken ct = default)
    {
        var (sessionToken, sessionCookie) = KratosHttpHelpers.SplitCredential(sessionCredential);
        var isBrowser = sessionCookie is not null;
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);

        var initUrl = isBrowser ? "self-service/settings/browser" : "self-service/settings/api";
        var (status, body, resp) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Get,
            initUrl,
            sessionToken: sessionToken,
            cookieHeader: sessionCookie,
            ct: ct);

        if (status == 401)
            return AuthFlowErrors.InvalidSession;

        if (status != 200 || body?["id"]?.GetValue<string>() is not { Length: > 0 } flowId)
            return AuthFlowErrors.InvalidFlow;

        string? createDataJson = null;
        foreach (var node in body["ui"]?["nodes"]?.AsArray() ?? [])
        {
            if (string.Equals(node?["attributes"]?["name"]?.GetValue<string>(), "passkey_create_data", StringComparison.OrdinalIgnoreCase))
            {
                createDataJson = node?["attributes"]?["value"]?.GetValue<string>();
                break;
            }
        }

        if (string.IsNullOrWhiteSpace(createDataJson))
            return AuthFlowErrors.MethodDisabled("passkey");

        if (isBrowser)
        {
            var csrf = KratosHttpHelpers.ExtractCsrfToken(body) ?? string.Empty;
            var combinedCookies = CombineCookies(sessionCookie, KratosHttpHelpers.ExtractCookieHeader(resp));
            await flowStateStore.SaveBrowserFlowAsync(flowId, new BrowserFlowState(csrf, combinedCookies));
        }

        return new PasskeyChallengeDto(flowId, createDataJson);
    }

    public async Task<ErrorOr<Success>> FinishPasskeyRegistration(
        string sessionCredential,
        string flowId,
        string credentialJson,
        CancellationToken ct = default)
    {
        var (sessionToken, sessionCookie) = KratosHttpHelpers.SplitCredential(sessionCredential);
        var flowState = await flowStateStore.TakeBrowserFlowAsync(flowId);
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);

        object payload = flowState is not null
            ? new { method = "passkey", passkey_settings_register = credentialJson, csrf_token = flowState.CsrfToken }
            : new { method = "passkey", passkey_settings_register = credentialJson };

        var (status, body, _) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Post,
            $"self-service/settings?flow={Uri.EscapeDataString(flowId)}",
            payload,
            sessionToken: sessionToken,
            cookieHeader: flowState?.CookieHeader ?? sessionCookie,
            ct: ct);

        if (status == 200 && string.Equals(body?["state"]?.GetValue<string>(), "success", StringComparison.OrdinalIgnoreCase))
            return Result.Success;

        if (status == 401)
            return AuthFlowErrors.InvalidSession;

        return AuthFlowErrors.FlowRejected(KratosHttpHelpers.ExtractUiErrorMessage(body) ?? "Passkey registration failed.");
    }

    public async Task<ErrorOr<string>> ValidateSession(string sessionCredential, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sessionCredential))
            return AuthFlowErrors.InvalidSession;

        var (sessionToken, sessionCookie) = KratosHttpHelpers.SplitCredential(sessionCredential);
        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);

        var (status, body, _) = await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Get,
            "sessions/whoami",
            sessionToken: sessionToken,
            cookieHeader: sessionCookie,
            ct: ct);

        if (status == 200 &&
            body?["active"]?.GetValue<bool>() == true &&
            body["identity"]?["id"]?.GetValue<string>() is { Length: > 0 } identityId)
        {
            return identityId;
        }

        return AuthFlowErrors.InvalidSession;
    }

    public async Task<ErrorOr<Success>> SignOut(string sessionCredential, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(sessionCredential))
            return Result.Success;

        var client = httpClientFactory.CreateClient(KratosHttpHelpers.PublicClientName);
        if (KratosHttpHelpers.IsKratosSessionCookie(sessionCredential))
        {
            var (initStatus, initBody, _) = await KratosHttpHelpers.SendJsonAsync(
                client,
                HttpMethod.Get,
                "self-service/logout/browser",
                cookieHeader: sessionCredential,
                ct: ct);

            var logoutToken = initBody?["logout_token"]?.GetValue<string>();
            if (initStatus == 200 && !string.IsNullOrWhiteSpace(logoutToken))
            {
                await KratosHttpHelpers.SendJsonAsync(
                    client,
                    HttpMethod.Get,
                    $"self-service/logout?token={Uri.EscapeDataString(logoutToken)}",
                    cookieHeader: sessionCredential,
                    ct: ct);
            }

            return Result.Success;
        }

        await KratosHttpHelpers.SendJsonAsync(
            client,
            HttpMethod.Delete,
            "self-service/logout/api",
            new { session_token = sessionCredential },
            ct: ct);

        return Result.Success;
    }

    private static string CombineCookies(string? first, string? second)
        => string.Join("; ", new[] { first, second }.Where(s => !string.IsNullOrWhiteSpace(s)));
}
