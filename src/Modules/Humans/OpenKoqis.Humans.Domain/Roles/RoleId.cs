using System.Diagnostics;
using OpenKoqis.Shared.Kernel;

namespace OpenKoqis.Humans.Domain.Roles;

/// <summary>
/// Identifier of a role.
/// </summary>
[DebuggerDisplay("RoleId({Value})")]
public readonly record struct RoleId(Guid Value) : IEntityId<RoleId, Guid>
{
    /// <summary>
    /// A new time-ordered (version 7) id.
    /// </summary>
    public static RoleId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
