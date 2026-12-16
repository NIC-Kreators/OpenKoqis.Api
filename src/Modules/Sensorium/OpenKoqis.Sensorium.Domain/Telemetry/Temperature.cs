using ErrorOr;

namespace OpenKoqis.Sensorium.Domain.Telemetry;

/// <summary>
/// Validated sensor temperature in degrees Celsius (-50 to 150 °C) owned by Sensorium's domain.
/// </summary>
public readonly record struct Temperature
{
    public const double MinCelsius = -50.0;
    public const double MaxCelsius = 150.0;

    public double Celsius { get; }

    private Temperature(double celsius) => Celsius = celsius;

    public static ErrorOr<Temperature> Create(double celsius)
        => throw new NotImplementedException();

    public override string ToString() => $"{Celsius:0.##}°C";
}
