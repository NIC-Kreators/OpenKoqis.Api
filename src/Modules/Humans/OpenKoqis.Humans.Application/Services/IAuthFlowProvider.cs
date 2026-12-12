using ErrorOr;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Domain.Users.Types;

namespace OpenKoqis.Humans.Application.Services;

/// <summary>
/// Provider-agnostic authentication and credential-setup flow port, expressed in OpenKoqis terms.
/// </summary>
public interface IAuthFlowProvider
{
    /// <summary>
    /// Returns the sign-in methods currently enabled in the identity provider configuration.
    /// </summary>
    Task<ErrorOr<AuthMethodsDto>> GetMethods(CancellationToken ct = default);

    /// <summary>
    /// Signs in with a login and password and returns the provider session credential.
    /// </summary>
    Task<ErrorOr<AuthSessionDto>> SignInWithPassword(Login login, string password, CancellationToken ct = default);

    /// <summary>
    /// Starts a passwordless passkey sign-in flow and returns the WebAuthn challenge for the client.
    /// </summary>
    Task<ErrorOr<PasskeyChallengeDto>> StartPasskeySignIn(CancellationToken ct = default);

    /// <summary>
    /// Completes a passkey sign-in flow with the WebAuthn assertion JSON from the client.
    /// </summary>
    Task<ErrorOr<AuthSessionDto>> FinishPasskeySignIn(string flowId, string credentialJson, CancellationToken ct = default);

    /// <summary>
    /// Starts an email one-time code sign-in flow, sending a code to the identity's email address.
    /// </summary>
    Task<ErrorOr<EmailCodeChallengeDto>> StartEmailCodeSignIn(Login login, CancellationToken ct = default);

    /// <summary>
    /// Completes an email one-time code sign-in flow with the code received by email.
    /// </summary>
    Task<ErrorOr<AuthSessionDto>> FinishEmailCodeSignIn(string flowId, Login login, string code, CancellationToken ct = default);

    /// <summary>
    /// Starts a browser OIDC sign-in flow for <paramref name="providerId"/>, returning the external redirect URL
    /// and any state/cookies the HTTP edge must forward.
    /// </summary>
    Task<ErrorOr<OidcStartDto>> StartOidcSignIn(string providerId, Uri returnTo, CancellationToken ct = default);

    /// <summary>
    /// Completes a browser OIDC sign-in flow after the external provider redirected back through the callback path.
    /// </summary>
    Task<ErrorOr<AuthSessionDto>> CompleteOidcSignIn(string stateId, string returnToCode, CancellationToken ct = default);

    /// <summary>
    /// Signs in with a native mobile OIDC ID token (e.g. Sign in with Google or Apple).
    /// </summary>
    Task<ErrorOr<AuthSessionDto>> SignInWithOidcIdToken(string providerId, string idToken, string? nonce = null, CancellationToken ct = default);

    /// <summary>
    /// Accepts a one-time invite (recovery flow + code) and opens a privileged session for credential set-up.
    /// </summary>
    Task<ErrorOr<AuthSessionDto>> AcceptInvite(string flowId, string code, CancellationToken ct = default);

    /// <summary>
    /// Sets or changes the password of the identity owning <paramref name="sessionCredential"/>.
    /// </summary>
    Task<ErrorOr<Success>> SetPassword(string sessionCredential, string password, CancellationToken ct = default);

    /// <summary>
    /// Starts passkey registration for the identity owning <paramref name="sessionCredential"/>.
    /// </summary>
    Task<ErrorOr<PasskeyChallengeDto>> StartPasskeyRegistration(string sessionCredential, CancellationToken ct = default);

    /// <summary>
    /// Completes passkey registration with the WebAuthn attestation JSON from the client.
    /// </summary>
    Task<ErrorOr<Success>> FinishPasskeyRegistration(string sessionCredential, string flowId, string credentialJson, CancellationToken ct = default);

    /// <summary>
    /// Returns the sign-in credentials currently configured for <paramref name="identityId"/>.
    /// </summary>
    Task<ErrorOr<UserCredentialsDto>> GetCredentials(string identityId, CancellationToken ct = default);

    /// <summary>
    /// Removes the password credential for <paramref name="identityId"/> (e.g. switching to passkey-only).
    /// Requires a privileged session and at least one other remaining sign-in credential.
    /// </summary>
    Task<ErrorOr<Success>> RemovePassword(string sessionCredential, string identityId, CancellationToken ct = default);

    /// <summary>
    /// Removes a registered passkey <paramref name="credentialId"/> from <paramref name="identityId"/>.
    /// Requires a privileged session and at least one other remaining sign-in credential.
    /// </summary>
    Task<ErrorOr<Success>> RemovePasskey(string sessionCredential, string identityId, string credentialId, CancellationToken ct = default);

    /// <summary>
    /// Validates <paramref name="sessionCredential"/> and returns the active identity's provider-side id.
    /// </summary>
    Task<ErrorOr<string>> ValidateSession(string sessionCredential, CancellationToken ct = default);

    /// <summary>
    /// Revokes the session identified by <paramref name="sessionCredential"/>. Revoking an already invalid session succeeds.
    /// </summary>
    Task<ErrorOr<Success>> SignOut(string sessionCredential, CancellationToken ct = default);
}
