using ErrorOr;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Humans.Application.Features.Users.Errors;

/// <summary>
/// Errors produced by the user management use cases.
/// </summary>
public static class UserFeatureErrors
{
    public const string UserIdMetadataKey = "UserId";
    public const string IdentityIdMetadataKey = "IdentityId";

    public static Error NotFound(UserId id) => Error.NotFound(
        code: "User.NotFound",
        metadata: new Dictionary<string, object> { [UserIdMetadataKey] = id.ToString() });

    public static Error NotFoundByIdentity(string identityId) => Error.NotFound(
        code: "User.NotFoundByIdentity",
        metadata: new Dictionary<string, object> { [IdentityIdMetadataKey] = identityId });

    /// <summary>
    /// The actor tried to change their own role or dedicated access.
    /// </summary>
    public static Error CannotChangeOwnAccess => Error.Forbidden(code: "User.CannotChangeOwnAccess");
}
