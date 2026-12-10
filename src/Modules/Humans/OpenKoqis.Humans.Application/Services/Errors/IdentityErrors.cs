using ErrorOr;
using OpenKoqis.Humans.Domain.Users.Types;

namespace OpenKoqis.Humans.Application.Services.Errors;

/// <summary>
/// Errors produced by <see cref="IIdentityProvider"/> and the use cases around it.
/// </summary>
public static class IdentityErrors
{
    public const string LoginMetadataKey = "Login";
    public const string IdentityIdMetadataKey = "IdentityId";
    public const string ReasonMetadataKey = "Reason";

    public static Error NotFound(Login login) => Error.NotFound(
        code: "Identity.NotFound",
        metadata: new Dictionary<string, object> { [LoginMetadataKey] = login.Value });

    public static Error NotFoundById(string identityId) => Error.NotFound(
        code: "Identity.NotFoundById",
        metadata: new Dictionary<string, object> { [IdentityIdMetadataKey] = identityId });

    /// <summary>
    /// The identity with <paramref name="login"/> exists but is disabled, and OpenKoqis may not manage identities
    /// to enable it.
    /// </summary>
    public static Error Disabled(Login login) => Error.Conflict(
        code: "Identity.Disabled",
        metadata: new Dictionary<string, object> { [LoginMetadataKey] = login.Value });

    public static Error AlreadyExists(Login login) => Error.Conflict(
        code: "Identity.AlreadyExists",
        metadata: new Dictionary<string, object> { [LoginMetadataKey] = login.Value });

    public static Error InvalidCredentials => Error.Unauthorized(code: "Identity.InvalidCredentials");

    public static Error InvalidRefreshToken => Error.Unauthorized(code: "Identity.InvalidRefreshToken");

    public static Error EmptyPassword => Error.Validation(code: "Identity.EmptyPassword");

    /// <summary>
    /// The identity provider rejected <paramref name="login"/> under its own rules for usernames or emails.
    /// </summary>
    public static Error LoginRejected(Login login, string reason) => Error.Validation(
        code: "Identity.LoginRejected",
        metadata: new Dictionary<string, object>
        {
            [LoginMetadataKey] = login.Value,
            [ReasonMetadataKey] = reason,
        });

    /// <summary>
    /// The identity provider rejected the password under its password policy.
    /// </summary>
    public static Error PasswordRejected(string reason) => Error.Validation(
        code: "Identity.PasswordRejected",
        metadata: new Dictionary<string, object> { [ReasonMetadataKey] = reason });
}
