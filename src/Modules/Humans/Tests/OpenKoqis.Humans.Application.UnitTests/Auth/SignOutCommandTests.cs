using AwesomeAssertions;
using ErrorOr;
using NSubstitute;
using OpenKoqis.Humans.Application.Features.Auth.Commands;
using OpenKoqis.Humans.Application.Services;

namespace OpenKoqis.Humans.Application.UnitTests.Auth;

public class SignOutCommandTests
{
    private readonly IIdentityProvider _identityProvider = Substitute.For<IIdentityProvider>();

    private SignOutCommandHandler CreateHandler() => new(_identityProvider);

    /// <summary>
    /// A refresh token is revoked at the identity provider and sign-out succeeds.
    /// </summary>
    [Test]
    public async Task Handle_RefreshToken_RevokesItAndSucceeds()
    {
        // Arrange
        _identityProvider.RevokeTokens("refresh-1", Arg.Any<CancellationToken>()).Returns(Result.Success);

        // Act
        var result = await CreateHandler().Handle(new SignOutCommandRequest { RefreshToken = "refresh-1" }, CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        await _identityProvider.Received(1).RevokeTokens("refresh-1", Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// A failure of the identity provider while revoking is returned as it is.
    /// </summary>
    [Test]
    public async Task Handle_ProviderFails_ReturnsProviderError()
    {
        // Arrange
        var error = Error.Failure("Identity.Unavailable", "The identity provider is unavailable.");
        _identityProvider.RevokeTokens(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(error);

        // Act
        var result = await CreateHandler().Handle(new SignOutCommandRequest { RefreshToken = "refresh-1" }, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Should().Be(error);
    }

    /// <summary>
    /// A blank refresh token succeeds without reaching the identity provider.
    /// </summary>
    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Handle_BlankRefreshToken_SucceedsWithoutCallingProvider(string refreshToken)
    {
        // Arrange
        var request = new SignOutCommandRequest { RefreshToken = refreshToken };

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        await _identityProvider.DidNotReceiveWithAnyArgs().RevokeTokens(default!, default);
    }
}
