using AwesomeAssertions;
using OpenKoqis.Shared.Kernel.Ids;

namespace OpenKoqis.Shared.Kernel.UnitTests.Ids;

public class UserIdTests
{
    /// <summary>
    /// <see cref="UserId.New"/> produces a non-empty, time-ordered (version 7) id.
    /// </summary>
    [Test]
    public void New_ReturnsNonDefaultVersion7Id()
    {
        // Act
        var id = UserId.New();

        // Assert
        id.Should().NotBe(default(UserId));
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
        var same = new UserId(guid) == new UserId(guid);
        var different = new UserId(guid) == UserId.New();

        // Assert
        same.Should().BeTrue();
        different.Should().BeFalse();
    }

    /// <summary>
    /// <see cref="UserId.ToString"/> is the bare <see cref="Guid"/>, so ids read naturally in messages and logs.
    /// </summary>
    [Test]
    public void ToString_ReturnsWrappedGuid()
    {
        // Arrange
        var guid = Guid.CreateVersion7();

        // Act
        var text = new UserId(guid).ToString();

        // Assert
        text.Should().Be(guid.ToString());
    }
}
