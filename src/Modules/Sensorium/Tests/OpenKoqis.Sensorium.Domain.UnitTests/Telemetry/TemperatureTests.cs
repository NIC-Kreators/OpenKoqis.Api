using AwesomeAssertions;
using OpenKoqis.Sensorium.Domain.Errors;
using OpenKoqis.Sensorium.Domain.Telemetry;

namespace OpenKoqis.Sensorium.Domain.UnitTests.Telemetry;

public class TemperatureTests
{
    [Test]
    [Arguments(-50f)]
    [Arguments(0f)]
    [Arguments(21.4f)]
    [Arguments(150f)]
    public void FromCelsius_WithinBounds_ReturnsTemperature(float celsius)
    {
        // Act
        var result = Temperature.FromCelsius(celsius);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Celsius.Should().Be(celsius);
    }

    [Test]
    [Arguments(-50.1f)]
    [Arguments(150.1f)]
    [Arguments(9999f)]
    [Arguments(float.NaN)]
    [Arguments(float.PositiveInfinity)]
    [Arguments(float.NegativeInfinity)]
    public void FromCelsius_OutOfBoundsOrNonFinite_ReturnsValidationError(float celsius)
    {
        // Act
        var result = Temperature.FromCelsius(celsius);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("Sensorium.Temperature.OutOfRange");
        result.FirstError.Metadata.Should().ContainKey(SensoriumErrors.ValueKey);
    }

    [Test]
    [Arguments(-58f, -50f)]
    [Arguments(32f, 0f)]
    [Arguments(68f, 20f)]
    [Arguments(212f, 100f)]
    [Arguments(302f, 150f)]
    public void FromFahrenheit_WithinBounds_ConvertsToCanonicalCelsiusAndRoundTrips(float fahrenheit, float expectedCelsius)
    {
        // Act
        var result = Temperature.FromFahrenheit(fahrenheit);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Celsius.Should().BeApproximately(expectedCelsius, 0.001f);
        result.Value.Fahrenheit.Should().BeApproximately(fahrenheit, 0.001f);
    }

    [Test]
    [Arguments(-58.5f)]
    [Arguments(302.5f)]
    [Arguments(float.NaN)]
    [Arguments(float.PositiveInfinity)]
    public void FromFahrenheit_OutOfBoundsOrNonFinite_ReturnsValidationError(float fahrenheit)
    {
        // Act
        var result = Temperature.FromFahrenheit(fahrenheit);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("Sensorium.Temperature.OutOfRange");
    }
}
