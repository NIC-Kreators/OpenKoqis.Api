using ErrorOr;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Auth.Commands;
using OpenKoqis.Humans.Application.Features.Auth.Queries;
using OpenKoqis.Humans.Application.Features.Users.Commands;
using OpenKoqis.Humans.Application.Features.Users.Queries;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.HttpApi.Contracts.V1;
using OpenKoqis.Humans.HttpApi.RootSetup;
using OpenKoqis.Humans.Infrastructure.Authentication;
using OpenKoqis.Humans.Infrastructure.Kratos;
using OpenKoqis.Shared.HttpApi.Authorization;
using OpenKoqis.Shared.HttpApi.Results;

namespace OpenKoqis.Humans.HttpApi.Endpoints.V1;

internal static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/auth").WithTags("Auth");

        group.MapGet("/root/status", GetRootSetupStatus)
            .AllowAnonymous()
            .WithName("GetRootSetupStatus")
            .WithSummary("Get root setup status")
            .WithDescription("Returns whether the initial root administrator account has already been configured.")
            .Produces<RootSetupStatusResponse>();

        group.MapPost("/root", CreateRootAdmin)
            .AllowAnonymous()
            .WithName("CreateRootAdmin")
            .WithSummary("Create root admin")
            .WithDescription(
                "Creates the initial root administrator account without handling credentials and returns a one-time "
                + "invite. Authorized by the root setup token; succeeds only while no root user exists.")
            .Produces<CreateRootAdminResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/methods", GetMethods)
            .AllowAnonymous()
            .WithName("GetAuthMethods")
            .WithSummary("Get enabled auth methods")
            .WithDescription("Returns the sign-in methods enabled in the identity provider configuration.")
            .Produces<AuthMethodsResponse>();

        group.MapPost("/sign-in/password", SignInWithPassword)
            .AllowAnonymous()
            .WithName("SignInWithPassword")
            .WithSummary("Sign in with password")
            .WithDescription("Authenticates a user with a login and password, setting an opaque session cookie and returning a session token.")
            .Produces<AuthSessionResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/sign-in/passkey/start", StartPasskeySignIn)
            .AllowAnonymous()
            .WithName("StartPasskeySignIn")
            .WithSummary("Start passkey sign-in")
            .WithDescription("Starts a passwordless passkey sign-in flow and returns WebAuthn challenge options.")
            .Produces<PasskeyChallengeResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost("/sign-in/passkey/finish", FinishPasskeySignIn)
            .AllowAnonymous()
            .WithName("FinishPasskeySignIn")
            .WithSummary("Finish passkey sign-in")
            .WithDescription("Completes a passkey sign-in flow with the WebAuthn assertion from the client.")
            .Produces<AuthSessionResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/sign-in/code/start", StartEmailCodeSignIn)
            .AllowAnonymous()
            .WithName("StartEmailCodeSignIn")
            .WithSummary("Start email code sign-in")
            .WithDescription("Sends a one-time sign-in code to the user's email address.")
            .Produces<EmailCodeChallengeResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost("/sign-in/code/finish", FinishEmailCodeSignIn)
            .AllowAnonymous()
            .WithName("FinishEmailCodeSignIn")
            .WithSummary("Finish email code sign-in")
            .WithDescription("Verifies the email one-time code and opens a session.")
            .Produces<AuthSessionResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/sign-in/oidc/{provider}", StartOidcSignIn)
            .AllowAnonymous()
            .WithName("StartOidcSignIn")
            .WithSummary("Start external OIDC sign-in")
            .WithDescription("Redirects the browser to the configured external OIDC provider.")
            .Produces(StatusCodes.Status302Found)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/oidc/complete", CompleteOidcSignIn)
            .AllowAnonymous()
            .WithName("CompleteOidcSignIn")
            .WithSummary("Complete external OIDC sign-in")
            .WithDescription("Exchanges the OIDC return code for a session after the callback completes.")
            .Produces<AuthSessionResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost("/sign-in/oidc/{provider}/id-token", SignInWithOidcIdToken)
            .AllowAnonymous()
            .WithName("SignInWithOidcIdToken")
            .WithSummary("Sign in with native OIDC ID token")
            .WithDescription("Authenticates a mobile client using a native Google or Apple ID token.")
            .Produces<AuthSessionResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/invite/accept", AcceptInvite)
            .AllowAnonymous()
            .WithName("AcceptInvite")
            .WithSummary("Accept invite")
            .WithDescription("Redeems a one-time invite code and opens a privileged session for setting up credentials.")
            .Produces<AuthSessionResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/credentials", GetCredentials)
            .RequireCaller()
            .WithName("GetCredentials")
            .WithSummary("Get my sign-in credentials")
            .WithDescription(
                "Returns the sign-in methods currently configured for the signed-in user (password, passkeys, linked OIDC) "
                + "and whether each can be removed without locking the user out.")
            .Produces<UserCredentialsResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/credentials/password", SetPassword)
            .RequireCaller()
            .WithName("SetPassword")
            .WithSummary("Set password")
            .WithDescription("Sets or updates the password for the currently signed-in user.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapDelete("/credentials/password", RemovePassword)
            .RequireCaller()
            .WithName("RemovePassword")
            .WithSummary("Remove password")
            .WithDescription(
                "Removes the password credential from the signed-in user's account (e.g. switching to passkey-only). "
                + "Requires a fresh session and at least one other remaining sign-in credential.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/credentials/passkey/start", StartPasskeyRegistration)
            .RequireCaller()
            .WithName("StartPasskeyRegistration")
            .WithSummary("Start passkey registration")
            .WithDescription("Starts passkey registration for the signed-in user and returns WebAuthn creation options.")
            .Produces<PasskeyChallengeResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapPost("/credentials/passkey/finish", FinishPasskeyRegistration)
            .RequireCaller()
            .WithName("FinishPasskeyRegistration")
            .WithSummary("Finish passkey registration")
            .WithDescription("Completes passkey registration with the WebAuthn attestation from the client.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapDelete("/credentials/passkey/{credentialId}", RemovePasskey)
            .RequireCaller()
            .WithName("RemovePasskey")
            .WithSummary("Remove passkey")
            .WithDescription(
                "Removes a registered passkey from the signed-in user's account. "
                + "Requires a fresh session and at least one other remaining sign-in credential.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/sign-out", SignOut)
            .AllowAnonymous()
            .WithName("SignOut")
            .WithSummary("Sign out")
            .WithDescription("Revokes the active session from the session cookie or Authorization header and clears the cookie.")
            .Produces(StatusCodes.Status204NoContent);

        group.MapGet("/me", GetCurrentUser)
            .RequireCaller()
            .WithName("GetCurrentUser")
            .WithSummary("Get current user")
            .WithDescription("Returns the profile of the currently signed-in user along with their effective access permissions.")
            .Produces<CurrentUserResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return api;
    }

    private static async Task<IResult> GetRootSetupStatus(ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new GetRootSetupStatusQueryRequest(), ct);
        return result.Match(
            status => (IResult)TypedResults.Ok(RootSetupStatusResponse.From(status)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> CreateRootAdmin(
        CreateRootAdminRequest request,
        RootSetupToken setupToken,
        ISender sender,
        CancellationToken ct)
    {
        if (!setupToken.Matches(request.SetupToken))
            return new List<Error> { RootSetupErrors.InvalidToken }.ToProblem();

        var result = await sender.Send(
            new CreateRootAdminCommandRequest
            {
                Login = request.Login,
                FullName = request.FullName,
                Email = request.Email,
            },
            ct);

        return result.Match(
            value => TypedResults.Created(
                $"/api/v1/users/{value.User.Id.Value}",
                new CreateRootAdminResponse(
                    UserResponse.From(value.User),
                    value.Invite is null ? null : InviteResponse.From(value.Invite))),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> GetMethods(ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new GetAuthMethodsQueryRequest(), ct);
        return result.Match(
            methods => (IResult)TypedResults.Ok(AuthMethodsResponse.From(methods)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> SignInWithPassword(
        SignInRequest request,
        HttpContext httpContext,
        ISessionStore sessionStore,
        IOptionsMonitor<KratosOptions> kratosOptions,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(
            new SignInCommandRequest { Login = request.Login, Password = request.Password },
            ct);

        return await IssueSessionResponseAsync(result, httpContext, sessionStore, kratosOptions, ct);
    }

    private static async Task<IResult> StartPasskeySignIn(ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new StartPasskeySignInCommandRequest(), ct);
        return result.Match(
            challenge => (IResult)TypedResults.Ok(PasskeyChallengeResponse.From(challenge)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> FinishPasskeySignIn(
        FinishPasskeySignInRequest request,
        HttpContext httpContext,
        ISessionStore sessionStore,
        IOptionsMonitor<KratosOptions> kratosOptions,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(
            new FinishPasskeySignInCommandRequest
            {
                FlowId = request.FlowId,
                CredentialJson = request.Credential.GetRawText(),
            },
            ct);

        return await IssueSessionResponseAsync(result, httpContext, sessionStore, kratosOptions, ct);
    }

    private static async Task<IResult> StartEmailCodeSignIn(
        StartEmailCodeSignInRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(new StartEmailCodeSignInCommandRequest { Login = request.Login }, ct);
        return result.Match(
            challenge => (IResult)TypedResults.Ok(EmailCodeChallengeResponse.From(challenge)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> FinishEmailCodeSignIn(
        FinishEmailCodeSignInRequest request,
        HttpContext httpContext,
        ISessionStore sessionStore,
        IOptionsMonitor<KratosOptions> kratosOptions,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(
            new FinishEmailCodeSignInCommandRequest
            {
                FlowId = request.FlowId,
                Login = request.Login,
                Code = request.Code,
            },
            ct);

        return await IssueSessionResponseAsync(result, httpContext, sessionStore, kratosOptions, ct);
    }

    private static async Task<IResult> StartOidcSignIn(
        string provider,
        HttpContext httpContext,
        IOptionsMonitor<KratosOptions> kratosOptions,
        ISender sender,
        CancellationToken ct)
    {
        var req = httpContext.Request;
        var returnTo = new Uri($"{req.Scheme}://{req.Host}/api/v1/auth/oidc/complete");

        var result = await sender.Send(
            new StartOidcSignInCommandRequest { ProviderId = provider, ReturnTo = returnTo },
            ct);

        if (result.IsError)
            return result.Errors.ToProblem();

        var start = result.Value;
        foreach (var setCookie in start.SetCookieHeaders)
            httpContext.Response.Headers.Append("Set-Cookie", setCookie);

        httpContext.Response.Cookies.Append(
            kratosOptions.CurrentValue.OidcStateCookieName,
            start.StateId,
            BuildAuthCookieOptions(httpContext, kratosOptions.CurrentValue.EphemeralFlowTtl));

        return TypedResults.Redirect(start.RedirectUrl.AbsoluteUri);
    }

    private static async Task<IResult> CompleteOidcSignIn(
        [FromQuery] string? code,
        HttpContext httpContext,
        ISessionStore sessionStore,
        IOptionsMonitor<KratosOptions> kratosOptions,
        ISender sender,
        CancellationToken ct)
    {
        var cookieName = kratosOptions.CurrentValue.OidcStateCookieName;
        var stateId = httpContext.Request.Cookies[cookieName] ?? string.Empty;
        httpContext.Response.Cookies.Delete(cookieName, BuildAuthCookieOptions(httpContext));

        var result = await sender.Send(
            new CompleteOidcSignInCommandRequest
            {
                StateId = stateId,
                ReturnToCode = code ?? string.Empty,
            },
            ct);

        return await IssueSessionResponseAsync(result, httpContext, sessionStore, kratosOptions, ct);
    }

    private static async Task<IResult> SignInWithOidcIdToken(
        string provider,
        OidcIdTokenSignInRequest request,
        HttpContext httpContext,
        ISessionStore sessionStore,
        IOptionsMonitor<KratosOptions> kratosOptions,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(
            new SignInWithOidcIdTokenCommandRequest
            {
                ProviderId = provider,
                IdToken = request.IdToken,
                Nonce = request.Nonce,
            },
            ct);

        return await IssueSessionResponseAsync(result, httpContext, sessionStore, kratosOptions, ct);
    }

    private static async Task<IResult> AcceptInvite(
        AcceptInviteRequest request,
        HttpContext httpContext,
        ISessionStore sessionStore,
        IOptionsMonitor<KratosOptions> kratosOptions,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(
            new AcceptInviteCommandRequest { FlowId = request.FlowId, Code = request.Code },
            ct);

        return await IssueSessionResponseAsync(result, httpContext, sessionStore, kratosOptions, ct);
    }

    private static async Task<IResult> GetCredentials(
        HttpContext httpContext,
        ISender sender,
        CancellationToken ct)
    {
        var identityId = httpContext.User.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(identityId))
            return new List<Error> { AuthErrors.MissingSubject }.ToProblem();

        var result = await sender.Send(new GetCredentialsQueryRequest { IdentityId = identityId }, ct);
        return result.Match(
            creds => (IResult)TypedResults.Ok(UserCredentialsResponse.From(creds)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> SetPassword(
        SetPasswordRequest request,
        HttpContext httpContext,
        ISender sender,
        CancellationToken ct)
    {
        var credential = GetAuthenticatedSessionCredential(httpContext);
        if (string.IsNullOrWhiteSpace(credential))
            return new List<Error> { AuthFlowErrors.InvalidSession }.ToProblem();

        var result = await sender.Send(
            new SetPasswordCommandRequest { SessionCredential = credential, Password = request.Password },
            ct);

        return result.Match(
            _ => (IResult)TypedResults.NoContent(),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> RemovePassword(
        HttpContext httpContext,
        ISender sender,
        CancellationToken ct)
    {
        var credential = GetAuthenticatedSessionCredential(httpContext);
        var identityId = httpContext.User.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(credential) || string.IsNullOrWhiteSpace(identityId))
            return new List<Error> { AuthFlowErrors.InvalidSession }.ToProblem();

        var result = await sender.Send(
            new RemovePasswordCommandRequest { SessionCredential = credential, IdentityId = identityId },
            ct);

        return result.Match(
            _ => (IResult)TypedResults.NoContent(),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> RemovePasskey(
        string credentialId,
        HttpContext httpContext,
        ISender sender,
        CancellationToken ct)
    {
        var credential = GetAuthenticatedSessionCredential(httpContext);
        var identityId = httpContext.User.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(credential) || string.IsNullOrWhiteSpace(identityId))
            return new List<Error> { AuthFlowErrors.InvalidSession }.ToProblem();

        var result = await sender.Send(
            new RemovePasskeyCommandRequest
            {
                SessionCredential = credential,
                IdentityId = identityId,
                CredentialId = credentialId,
            },
            ct);

        return result.Match(
            _ => (IResult)TypedResults.NoContent(),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> StartPasskeyRegistration(
        HttpContext httpContext,
        ISender sender,
        CancellationToken ct)
    {
        var credential = GetAuthenticatedSessionCredential(httpContext);
        if (string.IsNullOrWhiteSpace(credential))
            return new List<Error> { AuthFlowErrors.InvalidSession }.ToProblem();

        var result = await sender.Send(
            new StartPasskeyRegistrationCommandRequest { SessionCredential = credential },
            ct);

        return result.Match(
            challenge => (IResult)TypedResults.Ok(PasskeyChallengeResponse.From(challenge)),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> FinishPasskeyRegistration(
        FinishPasskeyRegistrationRequest request,
        HttpContext httpContext,
        ISender sender,
        CancellationToken ct)
    {
        var credential = GetAuthenticatedSessionCredential(httpContext);
        if (string.IsNullOrWhiteSpace(credential))
            return new List<Error> { AuthFlowErrors.InvalidSession }.ToProblem();

        var result = await sender.Send(
            new FinishPasskeyRegistrationCommandRequest
            {
                SessionCredential = credential,
                FlowId = request.FlowId,
                CredentialJson = request.Credential.GetRawText(),
            },
            ct);

        return result.Match(
            _ => (IResult)TypedResults.NoContent(),
            errors => errors.ToProblem());
    }

    private static async Task<IResult> SignOut(
        HttpContext httpContext,
        ISessionStore sessionStore,
        IOptionsMonitor<KratosOptions> kratosOptions,
        ISender sender,
        CancellationToken ct)
    {
        string? credential = null;

        if (httpContext.Request.Headers.TryGetValue("Authorization", out var authHeader))
        {
            var raw = authHeader.ToString();
            if (raw.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                credential = raw["Bearer ".Length..].Trim();
        }

        var cookieName = kratosOptions.CurrentValue.SessionCookieName;
        if (httpContext.Request.Cookies.TryGetValue(cookieName, out var opaqueId) && !string.IsNullOrWhiteSpace(opaqueId))
        {
            credential ??= await sessionStore.GetAsync(opaqueId, ct);
            await sessionStore.DeleteAsync(opaqueId, ct);
            httpContext.Response.Cookies.Delete(cookieName, BuildAuthCookieOptions(httpContext));
        }

        if (!string.IsNullOrWhiteSpace(credential))
            await sender.Send(new SignOutCommandRequest { SessionCredential = credential }, ct);

        return TypedResults.NoContent();
    }

    private static async Task<IResult> GetCurrentUser(HttpContext httpContext, ISender sender, CancellationToken ct)
    {
        var identityId = httpContext.User.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(identityId))
            return new List<Error> { AuthErrors.MissingSubject }.ToProblem();

        var result = await sender.Send(new GetCurrentUserQueryRequest { IdentityId = identityId }, ct);

        return result.Match(
            value => (IResult)TypedResults.Ok(CurrentUserResponse.From(value)),
            errors => errors.ToProblem());
    }

    private static string? GetAuthenticatedSessionCredential(HttpContext httpContext)
        => httpContext.Items.TryGetValue(KratosSessionAuthenticationDefaults.SessionCredentialItemKey, out var value)
            ? value as string
            : null;

    private static async Task<IResult> IssueSessionResponseAsync(
        ErrorOr<AuthSessionDto> result,
        HttpContext httpContext,
        ISessionStore sessionStore,
        IOptionsMonitor<KratosOptions> kratosOptions,
        CancellationToken ct)
    {
        if (result.IsError)
            return result.Errors.ToProblem();

        var session = result.Value;
        var opaqueId = await sessionStore.CreateAsync(session.SessionCredential, ct);
        var opts = kratosOptions.CurrentValue;

        httpContext.Response.Cookies.Append(
            opts.SessionCookieName,
            opaqueId,
            BuildAuthCookieOptions(httpContext, opts.SessionTtl));

        return TypedResults.Ok(AuthSessionResponse.From(session));
    }

    private static CookieOptions BuildAuthCookieOptions(HttpContext httpContext, TimeSpan? maxAge = null)
    {
        var env = httpContext.RequestServices.GetRequiredService<IHostEnvironment>();
        var isHttps = httpContext.Request.IsHttps;

        return new CookieOptions
        {
            HttpOnly = true,
            SameSite = env.IsDevelopment() && isHttps ? SameSiteMode.None : SameSiteMode.Lax,
            Secure = isHttps,
            Path = "/",
            MaxAge = maxAge,
        };
    }
}
