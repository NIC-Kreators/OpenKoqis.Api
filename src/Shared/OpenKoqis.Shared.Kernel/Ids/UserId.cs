using System.Diagnostics;

namespace OpenKoqis.Shared.Kernel.Ids;

/// <summary>
/// Identifier of a user. Lives in the kernel because modules other than Humans reference users.
/// </summary>
[DebuggerDisplay("UserId({Value})")]
public readonly record struct UserId(Guid Value) : IEntityId<UserId, Guid>
{
    /// <summary>
    /// A new time-ordered (version 7) id.
    /// </summary>
    public static UserId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
