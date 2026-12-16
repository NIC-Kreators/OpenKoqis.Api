using AwesomeAssertions;
using OpenKoqis.Sensorium.Domain.Filtering;

namespace OpenKoqis.Sensorium.Domain.UnitTests.Filtering;

public class ReadingWindowTests
{
    [Test]
    public void Add_WithinCapacity_StoresValuesInOrder()
    {
        // Arrange
        var window = new ReadingWindow(5);

        // Act
        window.Add(10);
        window.Add(20);
        window.Add(30);

        // Assert
        window.Count.Should().Be(3);
        Span<byte> buffer = stackalloc byte[5];
        var copied = window.CopyTo(buffer);
        copied.Should().Be(3);
        buffer[..copied].ToArray().Should().Equal(10, 20, 30);
    }

    [Test]
    public void Add_BeyondCapacity_EvictsOldestValues()
    {
        // Arrange
        var window = new ReadingWindow(3);

        // Act
        window.Add(10);
        window.Add(20);
        window.Add(30);
        window.Add(40);
        window.Add(50);

        // Assert
        window.Count.Should().Be(3);
        Span<byte> buffer = stackalloc byte[3];
        var copied = window.CopyTo(buffer);
        copied.Should().Be(3);
        buffer[..copied].ToArray().Should().Equal(30, 40, 50);
    }

    [Test]
    public void Reset_ClearsSamplesAndPendingDrop()
    {
        // Arrange
        var window = new ReadingWindow(5);
        window.Add(50);
        window.Add(52);
        window.PendingDrop = 10;

        // Act
        window.Reset();

        // Assert
        window.Count.Should().Be(0);
        window.PendingDrop.Should().BeNull();
    }
}
