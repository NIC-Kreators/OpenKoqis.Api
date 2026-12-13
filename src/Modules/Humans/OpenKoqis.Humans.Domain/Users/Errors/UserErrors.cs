using ErrorOr;

namespace OpenKoqis.Humans.Domain.Users.Errors;

/// <summary>
/// Errors produced by <see cref="User"/> invariants.
/// </summary>
public static class UserErrors
{
    public const string IdentityIdMetadataKey = "IdentityId";
    public const string UserRoleMetadataKey = "UserRole";
    public const string RequestedRoleMetadataKey = "RequestedRole";

    public static Error InvalidIdentityId => Error.Validation(code: "User.InvalidIdentityId");

    public static Error EmptyRoleId => Error.Validation(code: "User.EmptyRoleId");

    public static Error AtLeastOneAccessShouldBeDefined => Error.Validation(code: "User.AtLeastOneAccessShouldBeDefined");

    public static Error RootAlreadyExists => Error.Conflict(code: "User.RootAlreadyExists");

    public static Error RootCannotBeDeleted => Error.Forbidden(code: "User.RootCannotBeDeleted");

    public static Error AlreadyDeleted => Error.Conflict(code: "User.AlreadyDeleted");

    public static Error NotDeleted => Error.Conflict(code: "User.NotDeleted");

    /// <summary>
    /// Another persisted user, soft-deleted ones included, is already linked to the same identity.
    /// </summary>
    public static Error IdentityAlreadyLinked(string identityId) => Error.Conflict(
        code: "User.IdentityAlreadyLinked",
        metadata: new Dictionary<string, object> { [IdentityIdMetadataKey] = identityId });

    public static Error RootAccessIsImmutable => Error.Forbidden(code: "User.RootAccessIsImmutable");

    /// <summary>
    /// The role passed to a <see cref="User"/> operation is not the one the user is assigned to.
    /// </summary>
    public static Error RoleMismatch(string? userRole, string? requestedRole) => Error.Failure(
        code: "User.RoleMismatch",
        metadata: new Dictionary<string, object>
        {
            [UserRoleMetadataKey] = userRole ?? "-",
            [RequestedRoleMetadataKey] = requestedRole ?? "-",
        });
}
