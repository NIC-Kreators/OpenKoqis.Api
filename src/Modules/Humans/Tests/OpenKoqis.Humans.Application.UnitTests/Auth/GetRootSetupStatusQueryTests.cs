using AwesomeAssertions;
using NSubstitute;
using OpenKoqis.Humans.Application.Features.Auth.Queries;
using OpenKoqis.Humans.Application.Features.Users;

namespace OpenKoqis.Humans.Application.UnitTests.Auth;

public class GetRootSetupStatusQueryTests
{
    private readonly IUserReadStore _userReadStore = Substitute.For<IUserReadStore>();

    private GetRootSetupStatusQueryHandler CreateHandler() => new(_userReadStore);

    [Test]
    public async Task Handle_WhenRootDoesNotExist_ReturnsFalse()
    {
        // Arrange
        _userReadStore.IsRootConfigured(Arg.Any<CancellationToken>()).Returns(false);

        // Act
        var result = await CreateHandler().Handle(new GetRootSetupStatusQueryRequest(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.IsRootConfigured.Should().BeFalse();
        await _userReadStore.Received(1).IsRootConfigured(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_WhenRootExists_ReturnsTrue()
    {
        // Arrange
        _userReadStore.IsRootConfigured(Arg.Any<CancellationToken>()).Returns(true);

        // Act
        var result = await CreateHandler().Handle(new GetRootSetupStatusQueryRequest(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.IsRootConfigured.Should().BeTrue();
        await _userReadStore.Received(1).IsRootConfigured(Arg.Any<CancellationToken>());
    }
}
