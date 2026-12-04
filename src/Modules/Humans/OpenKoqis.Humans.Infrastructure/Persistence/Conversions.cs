using ErrorOr;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using OpenKoqis.Humans.Domain.Roles;
using OpenKoqis.Shared.Kernel.Access;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Humans.Infrastructure.Persistence;

/// <summary>
/// Stores a <see cref="UserId"/> as a <c>uuid</c>.
/// </summary>
internal sealed class UserIdConverter() : ValueConverter<UserId, Guid>(id => id.Value, value => new UserId(value));

/// <summary>
/// Stores a <see cref="RoleId"/> as a <c>uuid</c>.
/// </summary>
internal sealed class RoleIdConverter() : ValueConverter<RoleId, Guid>(id => id.Value, value => new RoleId(value));

/// <summary>
/// Stores a <see cref="LocationId"/> as a <c>uuid</c>.
/// </summary>
internal sealed class LocationIdConverter() : ValueConverter<LocationId, Guid>(id => id.Value, value => new LocationId(value));

/// <summary>
/// Conversions between domain values and their single-column representation.
/// </summary>
internal static class StoredValues
{
    /// <summary>
    /// Unwraps a value read back from the database. A value that does not parse is a corrupted row, so it throws.
    /// </summary>
    public static T Read<T>(ErrorOr<T> parsed, string column, string raw)
    {
        if (parsed.IsError)
        {
            throw new InvalidOperationException(
                $"The value '{raw}' stored in column '{column}' is invalid: {string.Join("; ", parsed.Errors.Select(e => e.Description))}");
        }

        return parsed.Value;
    }

    /// <summary>
    /// Writes an access set as its <see cref="Access.ToString"/> values.
    /// </summary>
    public static string[] ToColumn(HashSet<Access> accesses) => [.. accesses.Select(a => a.ToString()).Order()];

    /// <summary>
    /// Rebuilds an access set from the stored values.
    /// </summary>
    public static HashSet<Access> FromColumn(string[] values) =>
        [.. values.Select(v => Read(Access.Parse(v), "access", v))];

    /// <summary>
    /// Compares access sets by their sorted canonical strings, ignoring the order of permissions.
    /// </summary>
    public static ValueComparer<HashSet<Access>> AccessSetComparer { get; } = new(
        (left, right) => AreEqual(left, right),
        set => HashOf(set),
        set => new HashSet<Access>(set));

    private static bool AreEqual(HashSet<Access>? left, HashSet<Access>? right)
        => left is null || right is null
            ? left is null && right is null
            : Canonical(left).SequenceEqual(Canonical(right));

    private static int HashOf(HashSet<Access> set)
        => set.Aggregate(0, (hash, access) => hash ^ Canonical(access).GetHashCode());

    private static IEnumerable<string> Canonical(HashSet<Access> set) => set.Select(Canonical).Order();

    private static string Canonical(Access access) => $"{access.Resource}:{string.Join(',', access.Permissions.Order())}";
}
