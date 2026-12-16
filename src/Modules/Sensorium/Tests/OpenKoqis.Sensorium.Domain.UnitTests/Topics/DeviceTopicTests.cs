using AwesomeAssertions;
using OpenKoqis.Sensorium.Domain.Topics;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Sensorium.Domain.UnitTests.Topics;

public class DeviceTopicTests
{
    [Test]
    [Arguments("hello", DeviceMessageKind.Hello)]
    [Arguments("telemetry", DeviceMessageKind.Telemetry)]
    [Arguments("alert", DeviceMessageKind.Alert)]
    [Arguments("status", DeviceMessageKind.Status)]
    public void Parse_ValidTopic_ExtractsDeviceIdAndKind(string subtopic, DeviceMessageKind expectedKind)
    {
        // Arrange
        var deviceId = DeviceId.New();
        var raw = $"devices/{deviceId}/{subtopic}";

        // Act
        var result = DeviceTopic.Parse(raw);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.DeviceId.Should().Be(deviceId);
        result.Value.Kind.Should().Be(expectedKind);
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("devices")]
    [Arguments("devices/01936d3f-9c2a-7e1b-a4f0-5d2c8e19b7a3")]
    [Arguments("devices/01936d3f-9c2a-7e1b-a4f0-5d2c8e19b7a3/telemetry/extra")]
    [Arguments("bins/01936d3f-9c2a-7e1b-a4f0-5d2c8e19b7a3/telemetry")]
    [Arguments("devices/not-a-guid/telemetry")]
    [Arguments("devices/00000000-0000-0000-0000-000000000000/telemetry")]
    [Arguments("devices/01936d3f-9c2a-7e1b-a4f0-5d2c8e19b7a3/unknown")]
    public void Parse_InvalidTopic_ReturnsValidationError(string raw)
    {
        // Act
        var result = DeviceTopic.Parse(raw);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Code.Should().Be("Sensorium.Topic.Invalid");
    }
}
