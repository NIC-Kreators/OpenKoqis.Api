using System.Diagnostics;

namespace OpenKoqis.Shared.Kernel.Ids;

/// <summary>
/// Identifier of a location. Lives in the kernel because modules other than Geography reference locations.
/// </summary>
[DebuggerDisplay("LocationId({Value})")]
public readonly record struct LocationId(Guid Value) : IEntityId<LocationId, Guid>
{
    /// <summary>
    /// A new time-ordered (version 7) id.
    /// </summary>
    public static LocationId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
