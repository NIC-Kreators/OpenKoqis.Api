using AwesomeAssertions;
using OpenKoqis.Sensorium.Domain.Errors;
using OpenKoqis.Sensorium.Domain.Telemetry;

namespace OpenKoqis.Sensorium.Domain.UnitTests.Telemetry;

public class FillLevelTests
{
    [Test]
    [Arguments(0)]
    [Arguments(50)]
    [Arguments(100)]
    public void Create_WithinBounds_ReturnsFillLevel(int value)
    {
        // Act
        var result = FillLevel.Create(value);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Value.Should().Be((byte)value);
    }

    [Test]
    [Arguments(-1)]
    [Arguments(-100)]
    [Arguments(101)]
    [Arguments(999)]
    public void Create_OutOfBounds_ReturnsValidationError(int value)
    {
        // Act
        var result = FillLevel.Create(value);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("Sensorium.FillLevel.OutOfRange");
        result.FirstError.Metadata.Should().ContainKey(SensoriumErrors.ValueKey);
        result.FirstError.Metadata![SensoriumErrors.ValueKey].Should().Be(value);
    }
}
