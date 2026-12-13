using System.Text.Json;

namespace OpenKoqis.Humans.HttpApi.Contracts.V1;

/// <summary>
/// Creates the root administrator without handling credentials; returns a one-time invite so the root
/// administrator can register their own passkey, password, or external provider.
/// </summary>
public sealed record CreateRootAdminRequest(string SetupToken, string Login, string FullName, string? Email = null);

/// <summary>
/// Signs a user in with a login and password.
/// </summary>
public sealed record SignInRequest(string Login, string Password);

/// <summary>
/// Completes a passwordless passkey sign-in flow with the WebAuthn assertion returned by the client.
/// </summary>
public sealed record FinishPasskeySignInRequest(string FlowId, JsonElement Credential);

/// <summary>
/// Starts an email one-time code sign-in flow.
/// </summary>
public sealed record StartEmailCodeSignInRequest(string Login);

/// <summary>
/// Completes an email one-time code sign-in flow.
/// </summary>
public sealed record FinishEmailCodeSignInRequest(string FlowId, string Login, string Code);

/// <summary>
/// Signs in with a native mobile OIDC ID token (e.g. Google or Apple).
/// </summary>
public sealed record OidcIdTokenSignInRequest(string IdToken, string? Nonce = null);

/// <summary>
/// Accepts a one-time invite (recovery flow and code) to open a privileged session for credential setup.
/// </summary>
public sealed record AcceptInviteRequest(string FlowId, string Code);

/// <summary>
/// Sets or changes the signed-in user's password.
/// </summary>
public sealed record SetPasswordRequest(string Password);

/// <summary>
/// Completes passkey registration for the signed-in user.
/// </summary>
public sealed record FinishPasskeyRegistrationRequest(string FlowId, JsonElement Credential);

/// <summary>
/// Creates a user without handling credentials.
/// </summary>
public sealed record CreateUserRequest(
    string Login,
    string FullName,
    string? Email,
    string? PhoneNumber,
    Guid? RoleId,
    IReadOnlyList<string>? DedicatedAccess);

/// <summary>
/// Updates a user's profile.
/// </summary>
public sealed record UpdateUserProfileRequest(string FullName, string? Email, string? PhoneNumber);

/// <summary>
/// Replaces a user's role and dedicated access.
/// </summary>
public sealed record UpdateUserAccessRequest(Guid? RoleId, IReadOnlyList<string>? DedicatedAccess);

/// <summary>
/// Creates a role.
/// </summary>
public sealed record CreateRoleRequest(string Name, IReadOnlyList<string> Accesses);

/// <summary>
/// Renames a role and replaces the accesses it bundles.
/// </summary>
public sealed record UpdateRoleRequest(string Name, IReadOnlyList<string> Accesses);
