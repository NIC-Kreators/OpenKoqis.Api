namespace OpenKoqis.Humans.Application.Dto;

/// <summary>
/// Whether the initial root administrator account has been configured.
/// </summary>
public sealed record RootSetupStatusDto(bool IsRootConfigured);

/// <summary>
/// A one-time invite issued for an identity so the user can accept it and configure their own credentials.
/// </summary>
public sealed record InviteDto(string FlowId, string Code, DateTimeOffset ExpiresAt);

/// <summary>
/// An enabled external OIDC provider advertised by the identity provider.
/// </summary>
public sealed record OidcProviderDto(string Id, string Label);

/// <summary>
/// Sign-in methods currently enabled in the identity provider configuration.
/// </summary>
public sealed record AuthMethodsDto(
    bool Password,
    bool Passkey,
    bool EmailCode,
    IReadOnlyList<OidcProviderDto> OidcProviders,
    string? RecommendedMethod = null);

/// <summary>
/// An active session returned by an authentication or invite-acceptance flow.
/// </summary>
/// <param name="IdentityId">The provider-side identity id.</param>
/// <param name="SessionCredential">The opaque provider session token or cookie value.</param>
public sealed record AuthSessionDto(string IdentityId, string SessionCredential);

/// <summary>
/// WebAuthn challenge data relayed to the client for passkey registration or sign-in.
/// </summary>
/// <param name="FlowId">Opaque flow identifier passed back when finishing the ceremony.</param>
/// <param name="OptionsJson">Raw JSON object containing <c>publicKey</c> options for <c>navigator.credentials</c>.</param>
public sealed record PasskeyChallengeDto(string FlowId, string OptionsJson);

/// <summary>
/// Challenge state returned after requesting an email one-time sign-in code.
/// </summary>
public sealed record EmailCodeChallengeDto(string FlowId);

/// <summary>
/// Redirect details returned when starting an external OIDC browser sign-in flow.
/// </summary>
public sealed record OidcStartDto(Uri RedirectUrl, string StateId, IReadOnlyList<string> SetCookieHeaders);

/// <summary>
/// A registered passkey attached to a user's identity.
/// </summary>
public sealed record PasskeyInfoDto(string Id, string DisplayName, DateTimeOffset? AddedAt);

/// <summary>
/// A linked external OIDC provider attached to a user's identity.
/// </summary>
public sealed record LinkedOidcProviderDto(string Provider, string Subject);

/// <summary>
/// Summary of the sign-in credentials currently configured for a user, along with lockout-safe removal flags.
/// </summary>
public sealed record UserCredentialsDto(
    bool HasPassword,
    IReadOnlyList<PasskeyInfoDto> Passkeys,
    IReadOnlyList<LinkedOidcProviderDto> OidcProviders,
    bool CanRemovePassword,
    bool CanRemovePasskey);
