using AwesomeAssertions;
using OpenKoqis.Sensorium.Domain.Errors;
using OpenKoqis.Sensorium.Domain.Telemetry;

namespace OpenKoqis.Sensorium.Domain.UnitTests.Telemetry;

public class TemperatureTests
{
    [Test]
    [Arguments(-50.0)]
    [Arguments(0.0)]
    [Arguments(21.4)]
    [Arguments(150.0)]
    public void Create_WithinBounds_ReturnsTemperature(double celsius)
    {
        // Act
        var result = Temperature.Create(celsius);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Celsius.Should().Be(celsius);
    }

    [Test]
    [Arguments(-50.1)]
    [Arguments(150.1)]
    [Arguments(9999.0)]
    [Arguments(double.NaN)]
    [Arguments(double.PositiveInfinity)]
    [Arguments(double.NegativeInfinity)]
    public void Create_OutOfBoundsOrNonFinite_ReturnsValidationError(double celsius)
    {
        // Act
        var result = Temperature.Create(celsius);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("Sensorium.Temperature.OutOfRange");
        result.FirstError.Metadata.Should().ContainKey(SensoriumErrors.ValueKey);
    }
}
