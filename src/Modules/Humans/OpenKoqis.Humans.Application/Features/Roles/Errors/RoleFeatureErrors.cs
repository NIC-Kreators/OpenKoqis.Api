using ErrorOr;
using OpenKoqis.Humans.Domain.Roles;

namespace OpenKoqis.Humans.Application.Features.Roles.Errors;

/// <summary>
/// Errors produced by the role management use cases.
/// </summary>
public static class RoleFeatureErrors
{
    public const string RoleIdMetadataKey = "RoleId";
    public const string UsersCountMetadataKey = "UsersCount";

    public static Error NotFound(RoleId id) => Error.NotFound(
        code: "Role.NotFound",
        metadata: new Dictionary<string, object> { [RoleIdMetadataKey] = id.ToString() });

    /// <summary>
    /// The role is assigned to active users, and the deletion was not forced. The role id is in the metadata under
    /// <see cref="RoleIdMetadataKey"/>, the number of those users under <see cref="UsersCountMetadataKey"/>.
    /// </summary>
    public static Error HasAssignedUsers(RoleId roleId, int usersCount) => Error.Conflict(
        code: "Role.HasAssignedUsers",
        metadata: new Dictionary<string, object>
        {
            [RoleIdMetadataKey] = roleId.ToString(),
            [UsersCountMetadataKey] = usersCount,
        });

    /// <summary>
    /// The role change could not be pushed to the identity provider. Nothing was saved, so the request can be
    /// repeated. The role id is in the metadata under <see cref="RoleIdMetadataKey"/>.
    /// </summary>
    public static Error AccessProjectionFailed(RoleId roleId) => Error.Failure(
        code: "Role.AccessProjectionFailed",
        metadata: new Dictionary<string, object> { [RoleIdMetadataKey] = roleId.ToString() });
}
