using ErrorOr;

namespace OpenKoqis.Humans.Application.Services.Errors;

/// <summary>
/// Errors produced by <see cref="IAuthFlowProvider"/> and authentication flow use cases.
/// </summary>
public static class AuthFlowErrors
{
    public const string MethodMetadataKey = "Method";
    public const string ReasonMetadataKey = "Reason";

    public static Error MethodDisabled(string method) => Error.Validation(
        code: "AuthFlow.MethodDisabled",
        metadata: new Dictionary<string, object> { [MethodMetadataKey] = method });

    public static Error InvalidFlow => Error.Validation(code: "AuthFlow.InvalidFlow");

    public static Error InvalidCode => Error.Unauthorized(code: "AuthFlow.InvalidCode");

    public static Error InvalidSession => Error.Unauthorized(code: "AuthFlow.InvalidSession");

    public static Error OidcStateInvalid => Error.Validation(code: "AuthFlow.OidcStateInvalid");

    public static Error ReauthenticationRequired => Error.Forbidden(code: "AuthFlow.ReauthenticationRequired");

    public static Error CannotRemoveLastCredential => Error.Conflict(code: "AuthFlow.CannotRemoveLastCredential");

    public static Error CredentialNotFound => Error.NotFound(code: "AuthFlow.CredentialNotFound");

    public static Error FlowRejected(string reason) => Error.Validation(
        code: "AuthFlow.FlowRejected",
        metadata: new Dictionary<string, object> { [ReasonMetadataKey] = reason });
}
