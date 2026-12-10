using ErrorOr;

namespace OpenKoqis.Shared.Kernel.Errors;

/// <summary>
/// Errors produced while parsing an <see cref="Access.Access"/>.
/// </summary>
public static class AccessErrors
{
    public const string ReceivedMetadataKey = "Received";

    /// <summary>
    /// The access string is not of the form <c>resource:permission,permission</c>.
    /// </summary>
    public static Error InvalidAccessString(string received) =>
        Error.Validation(
            code: "Access.InvalidAccessString",
            metadata: new Dictionary<string, object> { [ReceivedMetadataKey] = received });

    /// <summary>
    /// The resource name does not satisfy <see cref="Rules.SystemNameRules"/>.
    /// </summary>
    public static Error InvalidResource(string received) =>
        Error.Validation(
            code: "Access.InvalidResource",
            metadata: new Dictionary<string, object> { [ReceivedMetadataKey] = received });

    /// <summary>
    /// A permission name does not satisfy <see cref="Rules.SystemNameRules"/>.
    /// </summary>
    public static Error NoPermissions =>
        Error.Validation(code: "Access.NoPermissions");

    /// <summary>
    /// A permission name does not satisfy <see cref="Rules.SystemNameRules"/>.
    /// </summary>
    public static Error InvalidPermission(string received) =>
        Error.Validation(
            code: "Access.InvalidPermission",
            metadata: new Dictionary<string, object> { [ReceivedMetadataKey] = received });
}
