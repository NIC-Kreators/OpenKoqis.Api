using OpenKoqis.Shared.Kernel.Access;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Shared.Application.Security;

/// <summary>
/// The authenticated user a request runs on behalf of, with the access they hold at that moment.
/// </summary>
/// <param name="UserId">The user.</param>
/// <param name="IsRoot">Whether the user is the root administrator, who is allowed everything.</param>
/// <param name="Access">
/// The user's effective access: their role's accesses merged with their dedicated access. Empty for the root.
/// </param>
public sealed record Caller(UserId UserId, bool IsRoot, IReadOnlySet<Access> Access)
{
    /// <summary>
    /// Whether the caller holds <paramref name="permission"/> on <paramref name="resource"/>. Always <c>true</c> for
    /// the root.
    /// </summary>
    public bool Allows(string resource, string permission)
        => IsRoot || Access.Allows(resource, permission);

    /// <summary>
    /// Whether the caller holds everything <paramref name="granted"/> gives, so may hand it to someone else. Always
    /// <c>true</c> for the root. See <see cref="AccessSetExtensions.Covers(IEnumerable{Access}, Access)"/>.
    /// </summary>
    public bool Covers(Access granted)
        => IsRoot || Access.Covers(granted);
}
