namespace OpenKoqis.Shared.Kernel.Access;

/// <summary>
/// Permission checks over a set of <see cref="Access"/> entries held by a caller.
/// </summary>
public static class AccessSetExtensions
{
    /// <summary>
    /// Checks whether any of <paramref name="accesses"/> grants <paramref name="permission"/> on <paramref name="resource"/>.
    /// An empty set grants nothing.
    /// </summary>
    /// <example>
    /// {"bin*", ["read"]} allows ("bin-group", "read") but not ("bin-group", "write").
    /// </example>
    public static bool Allows(this IEnumerable<Access> accesses, string resource, string permission)
    {
        ArgumentNullException.ThrowIfNull(accesses);
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);

        foreach (var access in accesses)
            if (access.Allows(resource, permission))
                return true;

        return false;
    }

    /// <summary>
    /// Checks whether <paramref name="holder"/> covers every permission of <paramref name="granted"/>: for each permission,
    /// some held access allows it on the resource of <paramref name="granted"/>. Different held accesses may cover
    /// different permissions. A <c>*</c> inside the names of <paramref name="granted"/> is treated as a literal character,
    /// so only a <c>*</c> in a held name can absorb it.
    /// </summary>
    /// <example>
    /// Held {"bin*", ["read"]} covers {"bin-*", ["read"]}; held {"bin-*", ["read"]} does not cover {"bin*", ["read"]}.
    /// </example>
    public static bool Covers(this IEnumerable<Access> holder, Access granted)
    {
        ArgumentNullException.ThrowIfNull(holder);
        ArgumentNullException.ThrowIfNull(granted);

        foreach (var permission in granted.Permissions)
            if (!holder.Allows(granted.Resource, permission))
                return false;

        return true;
    }

    /// <summary>
    /// Checks whether <paramref name="holder"/> covers every access in <paramref name="granted"/>.
    /// An empty <paramref name="granted"/> is always covered.
    /// </summary>
    public static bool Covers(this IEnumerable<Access> holder, IEnumerable<Access> granted)
    {
        ArgumentNullException.ThrowIfNull(holder);
        ArgumentNullException.ThrowIfNull(granted);

        foreach (var access in granted)
            if (!holder.Covers(access))
                return false;

        return true;
    }
}
