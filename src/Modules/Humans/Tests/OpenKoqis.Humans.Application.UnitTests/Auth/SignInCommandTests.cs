using AwesomeAssertions;
using NSubstitute;
using OpenKoqis.Humans.Application.Dto;
using OpenKoqis.Humans.Application.Features.Auth.Commands;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using OpenKoqis.Humans.Domain.Users.Types;

namespace OpenKoqis.Humans.Application.UnitTests.Auth;

public class SignInCommandTests
{
    private readonly IAuthFlowProvider _authFlowProvider = Substitute.For<IAuthFlowProvider>();

    private SignInCommandHandler CreateHandler() => new(_authFlowProvider);

    private static SignInCommandRequest RequestOf(string login = "ivan", string password = "secret")
        => new() { Login = login, Password = password };

    [Test]
    public async Task Handle_ValidCredentials_ReturnsSession()
    {
        var session = new AuthSessionDto("id-1", "session-token-1");
        _authFlowProvider.SignInWithPassword(Arg.Any<Login>(), "secret", Arg.Any<CancellationToken>())
            .Returns(session);

        var result = await CreateHandler().Handle(RequestOf(), CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Value.Should().Be(session);
    }

    [Test]
    public async Task Handle_ProviderRejectsCredentials_ReturnsProviderError()
    {
        _authFlowProvider.SignInWithPassword(Arg.Any<Login>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(IdentityErrors.InvalidCredentials);

        var result = await CreateHandler().Handle(RequestOf(), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Should().Be(IdentityErrors.InvalidCredentials);
    }

    [Test]
    public async Task Handle_MalformedLogin_ReturnsLoginErrorWithoutCallingProvider()
    {
        var result = await CreateHandler().Handle(RequestOf(login: "  "), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.Errors.Select(e => e.Code).Should().Contain("Login.Empty");
        await _authFlowProvider.DidNotReceiveWithAnyArgs().SignInWithPassword(default!, default!, default);
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Handle_BlankPassword_ReturnsEmptyPasswordWithoutCallingProvider(string password)
    {
        var result = await CreateHandler().Handle(RequestOf(password: password), CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().Be(IdentityErrors.EmptyPassword);
        await _authFlowProvider.DidNotReceiveWithAnyArgs().SignInWithPassword(default!, default!, default);
    }
}
