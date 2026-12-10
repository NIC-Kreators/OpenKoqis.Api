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
    /// The user change was saved, but its access could not be pushed to the identity provider. The user's tokens
    /// don't carry the change yet; repeating the access update re-projects it. The user id is in the metadata
    /// under <see cref="UserIdMetadataKey"/>.
    /// </summary>
    public static Error AccessProjectionFailed(UserId userId) => Error.Failure(
        code: "User.AccessProjectionFailed",
        metadata: new Dictionary<string, object> { [UserIdMetadataKey] = userId.ToString() });

    /// <summary>
    /// A password, blank or not, was given for a login whose identity already exists.
    /// </summary>
    public static Error PasswordNotAllowedForExistingIdentity =>
        Error.Validation(code: "User.PasswordNotAllowedForExistingIdentity");

    /// <summary>
    /// The actor tried to change their own role or dedicated access.
    /// </summary>
    public static Error CannotChangeOwnAccess => Error.Forbidden(code: "User.CannotChangeOwnAccess");
}
