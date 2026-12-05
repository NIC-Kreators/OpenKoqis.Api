using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Humans.HttpApi.Contracts;

/// <summary>
/// An access token and the refresh token that renews it.
/// </summary>
public sealed record TokensResponse(string AccessToken, string RefreshToken)
{
    internal static TokensResponse From(TokensDto dto) => new(dto.AccessToken, dto.RefreshToken);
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
/// The root administrator created by the setup call, with a signed-in token pair.
/// </summary>
public sealed record CreateRootAdminResponse(UserResponse User, TokensResponse Tokens);

/// <summary>
/// The signed-in user and the access they hold.
/// </summary>
/// <param name="User">The signed-in user.</param>
/// <param name="EffectiveAccess">
/// Role and dedicated access combined, written as <c>resource:permission,permission</c>.
/// </param>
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
/// <param name="Name">The resource name.</param>
/// <param name="Permissions">The allowed permissions, ordered ordinally.</param>
public sealed record ResourceResponse(string Name, IReadOnlyList<string> Permissions)
{
    internal static ResourceResponse From(Resource resource) => new(
        resource.Name,
        [.. resource.AllowedPermissions.Order(StringComparer.Ordinal)]);
}
