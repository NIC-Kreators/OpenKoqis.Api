using System.Diagnostics;

namespace OpenKoqis.Shared.Kernel.Ids;

/// <summary>
/// Identifier of a physical bin. Lives in the kernel because multiple modules (BinVentory, Sensorium, TimeMachine,
/// TruckBrain) reference bins without referencing each other.
/// </summary>
[DebuggerDisplay("BinId({Value})")]
public readonly record struct BinId(Guid Value) : IEntityId<BinId, Guid>
{
    /// <summary>
    /// A new time-ordered (version 7) id.
    /// </summary>
    public static BinId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
