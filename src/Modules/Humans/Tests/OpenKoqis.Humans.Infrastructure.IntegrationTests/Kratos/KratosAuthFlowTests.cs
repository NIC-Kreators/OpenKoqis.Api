using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Humans.Application.Services;
using static OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures.TestData;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Kratos;

public class KratosAuthFlowTests : HumansIntegrationTest
{
    [Test]
    public async Task GetMethods_ReturnsConfiguredMethods()
    {
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var authFlow = scope.ServiceProvider.GetRequiredService<IAuthFlowProvider>();

        var methods = await authFlow.GetMethods();

        methods.IsError.Should().BeFalse();
        methods.Value.Password.Should().BeTrue();
        methods.Value.Passkey.Should().BeTrue();
        methods.Value.EmailCode.Should().BeTrue();
    }

    [Test]
    public async Task EmailCodeSignIn_ViaMailpit_IssuesValidSessionAndSignsOut()
    {
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var identityProvider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var authFlow = scope.ServiceProvider.GetRequiredService<IAuthFlowProvider>();

        var email = UniqueEmail();
        var login = LoginOf(email);
        var created = await identityProvider.Create(login);
        created.IsError.Should().BeFalse();

        var started = await authFlow.StartEmailCodeSignIn(login);
        started.IsError.Should().BeFalse();

        var otp = await Fixture.KratosAdmin.WaitForEmailCodeAsync(email);
        var finished = await authFlow.FinishEmailCodeSignIn(started.Value.FlowId, login, otp);
        finished.IsError.Should().BeFalse();
        finished.Value.IdentityId.Should().Be(created.Value.Id);

        var validated = await authFlow.ValidateSession(finished.Value.SessionCredential);
        validated.IsError.Should().BeFalse();
        validated.Value.Should().Be(created.Value.Id);

        (await authFlow.SignOut(finished.Value.SessionCredential)).IsError.Should().BeFalse();
        (await authFlow.ValidateSession(finished.Value.SessionCredential)).IsError.Should().BeTrue();
    }

    [Test]
    public async Task StartPasskeySignIn_ReturnsWebAuthnChallenge()
    {
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var authFlow = scope.ServiceProvider.GetRequiredService<IAuthFlowProvider>();

        var challenge = await authFlow.StartPasskeySignIn();

        challenge.IsError.Should().BeFalse();
        challenge.Value.FlowId.Should().NotBeNullOrWhiteSpace();
        challenge.Value.OptionsJson.Should().Contain("publicKey");
    }
}
