using AwesomeAssertions;
using NSubstitute;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Auth.Commands;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Users.Types;
using static OpenKoqis.Humans.Application.UnitTests.Fixtures;

namespace OpenKoqis.Humans.Application.UnitTests.Auth;

public class SignInCommandTests
{
    private readonly IIdentityProvider _identityProvider = Substitute.For<IIdentityProvider>();
    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();

    private SignInCommandHandler CreateHandler() => new(_identityProvider, _userRepository);

    private static SignInCommandRequest RequestOf(string login = "ivan", string password = "secret")
        => new() { Login = login, Password = password };

    private void ArrangeIdentity(Identity? identity)
        => _identityProvider.FindByLogin(Arg.Any<Login>(), Arg.Any<CancellationToken>()).Returns(identity);

    private void ArrangeLinked(string identityId, bool isLinked)
        => _userRepository.IsIdentityLinkedToActiveUser(identityId, Arg.Any<CancellationToken>()).Returns(isLinked);

    /// <summary>
    /// An identity linked to an active user gets the tokens the identity provider issues for the credentials.
    /// </summary>
    [Test]
    public async Task Handle_LinkedIdentityAndValidCredentials_ReturnsIssuedTokens()
    {
        // Arrange
        var identity = IdentityOf();
        var tokens = new TokensDto("access", "refresh");
        ArrangeIdentity(identity);
        ArrangeLinked(identity.Id, true);
        _identityProvider.RequestTokens(identity.Login, "secret", Arg.Any<CancellationToken>())
            .Returns(tokens);

        // Act
        var result = await CreateHandler().Handle(RequestOf(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeFalse();
        result.Value.Should().Be(tokens);
    }

    /// <summary>
    /// Wrong credentials rejected by the identity provider are returned as they are.
    /// </summary>
    [Test]
    public async Task Handle_ProviderRejectsCredentials_ReturnsProviderError()
    {
        // Arrange
        var identity = IdentityOf();
        ArrangeIdentity(identity);
        ArrangeLinked(identity.Id, true);
        _identityProvider.RequestTokens(Arg.Any<Login>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(IdentityErrors.InvalidCredentials);

        // Act
        var result = await CreateHandler().Handle(RequestOf(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.FirstError.Should().Be(IdentityErrors.InvalidCredentials);
    }

    /// <summary>
    /// A login that is not a valid login fails with invalid credentials, not validation details, and reaches no port.
    /// </summary>
    [Test]
    public async Task Handle_MalformedLogin_ReturnsInvalidCredentialsWithoutCallingPorts()
    {
        // Arrange
        var request = RequestOf(login: "  ");

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().Be(IdentityErrors.InvalidCredentials);
        await _identityProvider.DidNotReceiveWithAnyArgs().FindByLogin(default!, default);
        await _identityProvider.DidNotReceiveWithAnyArgs().RequestTokens(default!, default!, default);
    }

    /// <summary>
    /// A blank password fails with invalid credentials and reaches no port.
    /// </summary>
    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Handle_BlankPassword_ReturnsInvalidCredentialsWithoutCallingPorts(string password)
    {
        // Arrange
        var request = RequestOf(password: password);

        // Act
        var result = await CreateHandler().Handle(request, CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().Be(IdentityErrors.InvalidCredentials);
        await _identityProvider.DidNotReceiveWithAnyArgs().FindByLogin(default!, default);
        await _identityProvider.DidNotReceiveWithAnyArgs().RequestTokens(default!, default!, default);
    }

    /// <summary>
    /// A login with no identity in the provider fails with invalid credentials and requests no tokens.
    /// </summary>
    [Test]
    public async Task Handle_UnknownLogin_ReturnsInvalidCredentialsWithoutRequestingTokens()
    {
        // Arrange
        ArrangeIdentity(null);

        // Act
        var result = await CreateHandler().Handle(RequestOf(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().Be(IdentityErrors.InvalidCredentials);
        await _identityProvider.DidNotReceiveWithAnyArgs().RequestTokens(default!, default!, default);
    }

    /// <summary>
    /// An identity no active user is linked to, because none exists or its user is soft-deleted, fails with invalid
    /// credentials and requests no tokens.
    /// </summary>
    [Test]
    public async Task Handle_IdentityNotLinkedToActiveUser_ReturnsInvalidCredentialsWithoutRequestingTokens()
    {
        // Arrange
        var identity = IdentityOf();
        ArrangeIdentity(identity);
        ArrangeLinked(identity.Id, false);

        // Act
        var result = await CreateHandler().Handle(RequestOf(), CancellationToken.None);

        // Assert
        result.IsError.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().Be(IdentityErrors.InvalidCredentials);
        await _userRepository.Received(1).IsIdentityLinkedToActiveUser(identity.Id, Arg.Any<CancellationToken>());
        await _identityProvider.DidNotReceiveWithAnyArgs().RequestTokens(default!, default!, default);
    }
}
