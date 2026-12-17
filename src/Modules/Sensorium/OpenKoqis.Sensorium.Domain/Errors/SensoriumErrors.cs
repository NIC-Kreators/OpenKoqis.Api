using ErrorOr;

namespace OpenKoqis.Sensorium.Domain.Errors;

/// <summary>
/// Domain error factories for Sensorium. Code and metadata only — no culture-specific prose.
/// </summary>
public static class SensoriumErrors
{
    public const string ValueKey = "Value";
    public const string MinKey = "Min";
    public const string MaxKey = "Max";

    public static Error FillLevelOutOfRange(int value, int min, int max) => Error.Validation(
        code: "Sensorium.FillLevel.OutOfRange",
        description: string.Empty,
        metadata: new Dictionary<string, object>
        {
            [ValueKey] = value,
            [MinKey] = min,
            [MaxKey] = max,
        });

    public static Error TemperatureOutOfRange(float celsius, float min, float max) => Error.Validation(
        code: "Sensorium.Temperature.OutOfRange",
        description: string.Empty,
        metadata: new Dictionary<string, object>
        {
            [ValueKey] = celsius,
            [MinKey] = min,
            [MaxKey] = max,
        });
}
