using System.Diagnostics;

namespace OpenKoqis.Shared.Kernel.Ids;

/// <summary>
/// Identifier of a sensor device. Lives in the kernel because multiple modules (BinVentory, Sensorium, ChipTune)
/// reference devices without referencing each other.
/// </summary>
[DebuggerDisplay("DeviceId({Value})")]
public readonly record struct DeviceId(Guid Value) : IEntityId<DeviceId, Guid>
{
    /// <summary>
    /// A new time-ordered (version 7) id.
    /// </summary>
    public static DeviceId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
