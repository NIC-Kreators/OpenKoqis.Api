using System.Text.Json;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Humans.HttpApi.Contracts.V1;

/// <summary>
/// Whether the initial root administrator account has been configured.
/// </summary>
public sealed record RootSetupStatusResponse(bool IsRootConfigured)
{
    internal static RootSetupStatusResponse From(RootSetupStatusDto dto) => new(dto.IsRootConfigured);
}

/// <summary>
/// A one-time invite allowing the user to accept it and configure their own credentials.
/// </summary>
public sealed record InviteResponse(string FlowId, string Code, DateTimeOffset ExpiresAt)
{
    internal static InviteResponse From(InviteDto dto) => new(dto.FlowId, dto.Code, dto.ExpiresAt);
}

/// <summary>
/// An enabled external OIDC sign-in provider.
/// </summary>
public sealed record OidcProviderResponse(string Id, string Label)
{
    internal static OidcProviderResponse From(OidcProviderDto dto) => new(dto.Id, dto.Label);
}

/// <summary>
/// Sign-in methods enabled in the identity provider configuration.
/// </summary>
public sealed record AuthMethodsResponse(
    bool Password,
    bool Passkey,
    bool EmailCode,
    IReadOnlyList<OidcProviderResponse> OidcProviders,
    string? RecommendedMethod)
{
    internal static AuthMethodsResponse From(AuthMethodsDto dto) => new(
        dto.Password,
        dto.Passkey,
        dto.EmailCode,
        [.. dto.OidcProviders.Select(OidcProviderResponse.From)],
        dto.RecommendedMethod);
}

/// <summary>
/// Session information returned to API/mobile clients after sign-in or invite acceptance.
/// Web clients also receive an HttpOnly opaque session cookie.
/// </summary>
public sealed record AuthSessionResponse(string IdentityId, string SessionToken)
{
    internal static AuthSessionResponse From(AuthSessionDto dto) => new(dto.IdentityId, dto.SessionCredential);
}

/// <summary>
/// WebAuthn challenge payload for passkey registration or sign-in.
/// </summary>
public sealed record PasskeyChallengeResponse(string FlowId, JsonElement Options)
{
    internal static PasskeyChallengeResponse From(PasskeyChallengeDto dto)
    {
        using var doc = JsonDocument.Parse(dto.OptionsJson);
        return new(dto.FlowId, doc.RootElement.Clone());
    }
}

/// <summary>
/// Flow state returned after sending an email one-time sign-in code.
/// </summary>
public sealed record EmailCodeChallengeResponse(string FlowId)
{
    internal static EmailCodeChallengeResponse From(EmailCodeChallengeDto dto) => new(dto.FlowId);
}

/// <summary>
/// A registered passkey on the signed-in user's account.
/// </summary>
public sealed record PasskeyInfoResponse(string Id, string DisplayName, DateTimeOffset? AddedAt)
{
    internal static PasskeyInfoResponse From(PasskeyInfoDto dto) => new(dto.Id, dto.DisplayName, dto.AddedAt);
}

/// <summary>
/// A linked external OIDC provider on the signed-in user's account.
/// </summary>
public sealed record LinkedOidcProviderResponse(string Provider, string Subject)
{
    internal static LinkedOidcProviderResponse From(LinkedOidcProviderDto dto) => new(dto.Provider, dto.Subject);
}

/// <summary>
/// Sign-in credentials currently configured for the signed-in user, with lockout-safe removal flags.
/// </summary>
public sealed record UserCredentialsResponse(
    bool HasPassword,
    IReadOnlyList<PasskeyInfoResponse> Passkeys,
    IReadOnlyList<LinkedOidcProviderResponse> OidcProviders,
    bool CanRemovePassword,
    bool CanRemovePasskey)
{
    internal static UserCredentialsResponse From(UserCredentialsDto dto) => new(
        dto.HasPassword,
        [.. dto.Passkeys.Select(PasskeyInfoResponse.From)],
        [.. dto.OidcProviders.Select(LinkedOidcProviderResponse.From)],
        dto.CanRemovePassword,
        dto.CanRemovePasskey);
}

/// <summary>
/// A user.
/// </summary>
public sealed record UserResponse(
    Guid Id,
    string IdentityId,
    string Login,
    string? Email,
    string? PhoneNumber,
    string FullName,
    bool IsRoot,
    Guid? RoleId,
    string? RoleName,
    IReadOnlyList<string> DedicatedAccess,
    Guid? LocationId,
    DateTime? DeletedAt)
{
    internal static UserResponse From(UserDto dto) => new(
        dto.Id.Value,
        dto.IdentityId,
        dto.Login,
        dto.Email,
        dto.PhoneNumber,
        dto.FullName,
        dto.IsRoot,
        dto.RoleId?.Value,
        dto.RoleName,
        dto.DedicatedAccess,
        dto.LocationId?.Value,
        dto.DeletedAt);
}

/// <summary>
/// The root administrator created by the setup call, together with a one-time invite when a new identity was created.
/// </summary>
public sealed record CreateRootAdminResponse(UserResponse User, InviteResponse? Invite);

/// <summary>
/// A newly created user, together with a one-time invite when an identity was created or re-enabled.
/// </summary>
public sealed record CreateUserResponse(UserResponse User, InviteResponse? Invite);

/// <summary>
/// The signed-in user and the access they hold.
/// </summary>
public sealed record CurrentUserResponse(UserResponse User, IReadOnlyList<string> EffectiveAccess)
{
    internal static CurrentUserResponse From(CurrentUserDto dto)
        => new(UserResponse.From(dto.User), dto.EffectiveAccess);
}

/// <summary>
/// A role.
/// </summary>
public sealed record RoleResponse(
    Guid Id,
    string Name,
    IReadOnlyList<string> Accesses,
    Guid CreatedBy,
    DateTime CreatedAt,
    DateTime UpdatedAt)
{
    internal static RoleResponse From(RoleDto dto) => new(
        dto.Id.Value,
        dto.Name,
        dto.Accesses,
        dto.CreatedBy.Value,
        dto.CreatedAt,
        dto.UpdatedAt);
}

/// <summary>
/// A role together with the number of active users holding it.
/// </summary>
public sealed record RoleSummaryResponse(
    Guid Id,
    string Name,
    IReadOnlyList<string> Accesses,
    Guid CreatedBy,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    int UsersCount)
{
    internal static RoleSummaryResponse From(RoleSummaryDto dto) => new(
        dto.Id.Value,
        dto.Name,
        dto.Accesses,
        dto.CreatedBy.Value,
        dto.CreatedAt,
        dto.UpdatedAt,
        dto.UsersCount);
}

/// <summary>
/// An account of the identity provider.
/// </summary>
public sealed record IdentityResponse(string Id, string Login, bool IsEnabled, bool IsLinked)
{
    internal static IdentityResponse From(IdentityDto dto) => new(dto.Id, dto.Login, dto.IsEnabled, dto.IsLinked);
}

/// <summary>
/// A resource that access can be granted on, with the permissions it allows.
/// </summary>
public sealed record ResourceResponse(string Name, IReadOnlyList<string> Permissions)
{
    internal static ResourceResponse From(Resource resource) => new(
        resource.Name,
        [.. resource.AllowedPermissions.Order(StringComparer.Ordinal)]);
}
