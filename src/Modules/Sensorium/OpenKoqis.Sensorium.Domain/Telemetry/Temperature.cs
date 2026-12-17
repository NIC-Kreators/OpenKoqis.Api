using System.Diagnostics;
using ErrorOr;

namespace OpenKoqis.Sensorium.Domain.Telemetry;

/// <summary>
/// Validated sensor temperature stored canonically in degrees Celsius (-50 to 150 °C) with Fahrenheit conversion
/// helpers at the boundaries.
/// </summary>
[DebuggerDisplay("{Celsius:0.##}°C ({Fahrenheit:0.##}°F)")]
public readonly record struct Temperature
{
    public const float MinCelsius = -50f;
    public const float MaxCelsius = 150f;

    public float Celsius { get; }

    public float Fahrenheit => (Celsius * (9f / 5f)) + 32f;

    private Temperature(float celsius) => Celsius = celsius;

    public static ErrorOr<Temperature> FromCelsius(float celsius)
        => throw new NotImplementedException();

    public static ErrorOr<Temperature> FromFahrenheit(float fahrenheit)
        => throw new NotImplementedException();

    public override string ToString() => $"{Celsius:0.##}°C";
}
