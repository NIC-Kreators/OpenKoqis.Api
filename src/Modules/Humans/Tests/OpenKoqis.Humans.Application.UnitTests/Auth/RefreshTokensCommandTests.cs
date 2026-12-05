using AwesomeAssertions;
using NSubstitute;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Auth.Commands;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;

namespace OpenKoqis.Humans.Application.UnitTests.Auth;

public class RefreshTokensCommandTests
{
    private readonly IIdentityProvider _identityProvider = Substitute.For<IIdentityProvider>();

    private RefreshTokensCommandHandler CreateHandler() => new(_identityProvider);

    /// <summary>
    /// A refresh token the identity provider accepts yields the new tokens.
    /// </summary>
    [Test]
    public async Task Handle_ValidRefreshToken_ReturnsNewTokens()
    {
        // Arrange
        var tokens = new TokensDto("access-2", "refresh-2");
        _identityProvider.RefreshTokens("refresh-1", Arg.Any<CancellationToken>()).Returns(tokens);

        // Act
        var result = await CreateHandler().Handle(new RefreshTokensCommandRequest { RefreshToken = "refresh-1" }, CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Should().Be(tokens);
    }

    /// <summary>
    /// A refresh token the identity provider rejects is returned as an invalid refresh token error.
    /// </summary>
    [Test]
    public async Task Handle_ProviderRejectsToken_ReturnsProviderError()
    {
        // Arrange
        _identityProvider.RefreshTokens(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(IdentityErrors.InvalidRefreshToken);

        // Act
        var result = await CreateHandler().Handle(new RefreshTokensCommandRequest { RefreshToken = "stale" }, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Should().Be(IdentityErrors.InvalidRefreshToken);
    }

    /// <summary>
    /// A blank refresh token fails with an invalid refresh token error and never reaches the identity provider.
    /// </summary>
    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Handle_BlankRefreshToken_ReturnsInvalidRefreshTokenWithoutCallingProvider(string refreshToken)
    {
        // Arrange
        var request = new RefreshTokensCommandRequest { RefreshToken = refreshToken };

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Should().Be(IdentityErrors.InvalidRefreshToken);
        await _identityProvider.DidNotReceiveWithAnyArgs().RefreshTokens(default!, default);
    }
}
