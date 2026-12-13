using AwesomeAssertions;
using ErrorOr;
using NSubstitute;
using OpenKoqis.Humans.Application.Features.Auth.Commands;
using OpenKoqis.Humans.Application.Services;

namespace OpenKoqis.Humans.Application.UnitTests.Auth;

public class SignOutCommandTests
{
    private readonly IAuthFlowProvider _authFlowProvider = Substitute.For<IAuthFlowProvider>();

    private SignOutCommandHandler CreateHandler() => new(_authFlowProvider);

    [Test]
    public async Task Handle_SessionCredential_RevokesItAndSucceeds()
    {
        _authFlowProvider.SignOut("session-1", Arg.Any<CancellationToken>()).Returns(Result.Success);

        var result = await CreateHandler().Handle(
            new SignOutCommandRequest { SessionCredential = "session-1" },
            CancellationToken.None);

        result.IsError.Should().BeFalse();
        await _authFlowProvider.Received(1).SignOut("session-1", Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ProviderFails_ReturnsProviderError()
    {
        var error = Error.Failure("AuthFlow.Unavailable");
        _authFlowProvider.SignOut(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(error);

        var result = await CreateHandler().Handle(
            new SignOutCommandRequest { SessionCredential = "session-1" },
            CancellationToken.None);

        result.IsError.Should().BeTrue();
        result.FirstError.Should().Be(error);
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Handle_BlankSessionCredential_SucceedsWithoutCallingProvider(string sessionCredential)
    {
        var result = await CreateHandler().Handle(
            new SignOutCommandRequest { SessionCredential = sessionCredential },
            CancellationToken.None);

        result.IsError.Should().BeFalse();
        await _authFlowProvider.DidNotReceiveWithAnyArgs().SignOut(default!, default);
    }
}
