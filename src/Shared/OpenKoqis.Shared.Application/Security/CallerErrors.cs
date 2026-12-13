using ErrorOr;
using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Shared.Application.Security;

/// <summary>
/// Errors produced when a <see cref="Caller"/> may not perform an operation.
/// </summary>
public static class CallerErrors
{
    public const string AccessMetadataKey = "Access";

    /// <summary>
    /// The caller tried to hand out <paramref name="access"/>, which their own access does not cover.
    /// </summary>
    public static Error AccessNotCovered(Access access) => Error.Forbidden(
        code: "Caller.AccessNotCovered",
        metadata: new Dictionary<string, object> { [AccessMetadataKey] = access.ToString() });
}
