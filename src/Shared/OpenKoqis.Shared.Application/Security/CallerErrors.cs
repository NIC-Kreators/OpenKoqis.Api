using ErrorOr;
using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Shared.Application.Security;

/// <summary>
/// Errors produced when a <see cref="Caller"/> may not perform an operation.
/// </summary>
public static class CallerErrors
{
    /// <summary>
    /// The caller tried to hand out <paramref name="access"/>, which their own access does not cover.
    /// </summary>
    public static Error AccessNotCovered(Access access) => Error.Forbidden(
        code: "Caller.AccessNotCovered",
        description: $"You cannot grant '{access}': your own access does not cover it.");
}
