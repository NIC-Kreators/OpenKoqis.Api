using System.Diagnostics;
using ErrorOr;

namespace OpenKoqis.Sensorium.Domain.Telemetry;

/// <summary>
/// Validated bin fill level percentage (0–100) owned by Sensorium's domain.
/// </summary>
[DebuggerDisplay("{Value}%")]
public readonly record struct FillLevel
{
    public const byte MinValue = 0;
    public const byte MaxValue = 100;

    public byte Value { get; }

    private FillLevel(byte value) => Value = value;

    public static ErrorOr<FillLevel> Create(int value)
        => throw new NotImplementedException();

    public override string ToString() => $"{Value}%";
}
