using AwesomeAssertions;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Shared.Kernel.UnitTests.Ids;

public class BinIdTests
{
    /// <summary>
    /// <see cref="BinId.New"/> produces a non-empty, time-ordered (version 7) id.
    /// </summary>
    [Test]
    public void New_ReturnsNonDefaultVersion7Id()
    {
        // Act
        var id = BinId.New();

        // Assert
        id.Should().NotBe(default(BinId));
        id.Value.Version.Should().Be(7);
    }

    /// <summary>
    /// Ids wrapping the same <see cref="Guid"/> are equal; ids wrapping different ones are not.
    /// </summary>
    [Test]
    public void Equality_FollowsWrappedValue()
    {
        // Arrange
        var guid = Guid.CreateVersion7();

        // Act
        var same = new BinId(guid) == new BinId(guid);
        var different = new BinId(guid) == BinId.New();

        // Assert
        same.Should().BeTrue();
        different.Should().BeFalse();
    }

    /// <summary>
    /// <see cref="BinId.ToString"/> is the bare <see cref="Guid"/>, so ids read naturally in messages and logs.
    /// </summary>
    [Test]
    public void ToString_ReturnsWrappedGuid()
    {
        // Arrange
        var guid = Guid.CreateVersion7();

        // Act
        var text = new BinId(guid).ToString();

        // Assert
        text.Should().Be(guid.ToString());
    }
}
