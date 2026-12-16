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
    public const string TopicKey = "Topic";
    public const string RawValueKey = "RawValue";

    public static Error FillLevelOutOfRange(int value, int min, int max) => Error.Validation(
        code: "Sensorium.FillLevel.OutOfRange",
        description: string.Empty,
        metadata: new Dictionary<string, object>
        {
            [ValueKey] = value,
            [MinKey] = min,
            [MaxKey] = max,
        });

    public static Error TemperatureOutOfRange(double celsius, double min, double max) => Error.Validation(
        code: "Sensorium.Temperature.OutOfRange",
        description: string.Empty,
        metadata: new Dictionary<string, object>
        {
            [ValueKey] = celsius,
            [MinKey] = min,
            [MaxKey] = max,
        });

    public static Error InvalidTopic(string topic) => Error.Validation(
        code: "Sensorium.Topic.Invalid",
        description: string.Empty,
        metadata: new Dictionary<string, object>
        {
            [TopicKey] = topic,
        });

    public static Error InvalidAlertKind(string rawValue) => Error.Validation(
        code: "Sensorium.AlertKind.Invalid",
        description: string.Empty,
        metadata: new Dictionary<string, object>
        {
            [RawValueKey] = rawValue,
        });

    public static Error InvalidStatus(string rawValue) => Error.Validation(
        code: "Sensorium.Status.Invalid",
        description: string.Empty,
        metadata: new Dictionary<string, object>
        {
            [RawValueKey] = rawValue,
        });
}
