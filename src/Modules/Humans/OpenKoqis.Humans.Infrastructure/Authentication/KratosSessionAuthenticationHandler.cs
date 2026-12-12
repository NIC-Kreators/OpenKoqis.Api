using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Infrastructure.Kratos;

namespace OpenKoqis.Humans.Infrastructure.Authentication;

public static class KratosSessionAuthenticationDefaults
{
    public const string AuthenticationScheme = "KratosSession";
    public const string SessionCredentialItemKey = "Humans.KratosSessionCredential";
}

/// <summary>
/// Authenticates requests against Ory Kratos via either <c>Authorization: Bearer &lt;token&gt;</c>
/// (mobile / API clients) or the Garnet-backed opaque <c>HttpOnly</c> session cookie (web clients).
/// Emits a <see cref="ClaimsPrincipal"/> carrying <c>sub</c> = the Kratos identity id.
/// </summary>
internal sealed class KratosSessionAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> schemeOptions,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    IAuthFlowProvider authFlowProvider,
    ISessionStore sessionStore,
    IOptionsMonitor<KratosOptions> kratosOptions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(schemeOptions, loggerFactory, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var credential = await ResolveSessionCredentialAsync();
        if (string.IsNullOrWhiteSpace(credential))
            return AuthenticateResult.NoResult();

        var validation = await authFlowProvider.ValidateSession(credential, Context.RequestAborted);
        if (validation.IsError)
            return AuthenticateResult.Fail("Invalid or expired session.");

        Context.Items[KratosSessionAuthenticationDefaults.SessionCredentialItemKey] = credential;

        var claims = new[] { new Claim("sub", validation.Value) };
        var identity = new ClaimsIdentity(claims, KratosSessionAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, KratosSessionAuthenticationDefaults.AuthenticationScheme);

        return AuthenticateResult.Success(ticket);
    }

    private async Task<string?> ResolveSessionCredentialAsync()
    {
        if (Request.Headers.TryGetValue("Authorization", out var authHeader))
        {
            var raw = authHeader.ToString();
            if (raw.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                var token = raw["Bearer ".Length..].Trim();
                if (!string.IsNullOrWhiteSpace(token))
                    return token;
            }
        }

        var cookieName = kratosOptions.CurrentValue.SessionCookieName;
        if (Request.Cookies.TryGetValue(cookieName, out var opaqueId) && !string.IsNullOrWhiteSpace(opaqueId))
        {
            return await sessionStore.GetAsync(opaqueId, Context.RequestAborted);
        }

        return null;
    }
}
