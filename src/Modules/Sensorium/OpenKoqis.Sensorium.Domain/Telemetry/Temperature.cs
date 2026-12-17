using System.Diagnostics;
using ErrorOr;
using OpenKoqis.Sensorium.Domain.Errors;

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

    public float Fahrenheit => (Celsius * 9f / 5f) + 32f;

    private Temperature(float celsius) => Celsius = celsius;

    public static ErrorOr<Temperature> FromCelsius(float celsius)
    {
        if (!float.IsFinite(celsius) || celsius is < MinCelsius or > MaxCelsius)
            return SensoriumErrors.TemperatureOutOfRange(celsius, MinCelsius, MaxCelsius);

        return new Temperature(celsius);
    }

    public static ErrorOr<Temperature> FromFahrenheit(float fahrenheit)
    {
        if (!float.IsFinite(fahrenheit))
            return SensoriumErrors.TemperatureOutOfRange(fahrenheit, MinCelsius, MaxCelsius);

        var celsius = (fahrenheit - 32f) * 5f / 9f;
        return FromCelsius(celsius);
    }

    public override string ToString() => $"{Celsius:0.##}°C";
}
