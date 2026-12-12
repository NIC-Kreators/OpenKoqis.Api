using ErrorOr;

namespace OpenKoqis.Shared.HttpApi.Versioning;

/// <summary>
/// Error factories for API versioning failures.
/// </summary>
public static class ApiVersionErrors
{
    public const string RequestedVersionKey = "RequestedVersion";

    public static Error Unsupported(string requestedVersion) => Error.Validation(
        code: "ApiVersion.Unsupported",
        description: string.Empty,
        metadata: new Dictionary<string, object> { [RequestedVersionKey] = requestedVersion });

    public static Error Invalid(string requestedVersion) => Error.Validation(
        code: "ApiVersion.Invalid",
        description: string.Empty,
        metadata: new Dictionary<string, object> { [RequestedVersionKey] = requestedVersion });

    public static Error Unspecified => Error.Validation(
        code: "ApiVersion.Unspecified",
        description: string.Empty);

    public static Error Ambiguous => Error.Validation(
        code: "ApiVersion.Ambiguous",
        description: string.Empty);
}
