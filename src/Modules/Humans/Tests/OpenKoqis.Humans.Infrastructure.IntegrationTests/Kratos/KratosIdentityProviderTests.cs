using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Application.Services.Errors;
using static OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures.TestData;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Kratos;

public class KratosIdentityProviderTests : HumansIntegrationTest
{
    [Test]
    public async Task CreateFindDisableDelete_FullLifecycleSucceeds()
    {
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var provider = scope.ServiceProvider.GetRequiredService<IIdentityProvider>();
        var login = LoginOf(UniqueEmail());

        var created = await provider.Create(login);
        created.IsError.Should().BeFalse();
        created.Value.Login.Should().Be(login);
        created.Value.IsEnabled.Should().BeTrue();

        var foundById = await provider.FindById(created.Value.Id);
        foundById.Should().Be(created.Value);

        var foundByLogin = await provider.FindByLogin(login);
        foundByLogin.Should().Be(created.Value);

        var duplicate = await provider.Create(login);
        duplicate.IsError.Should().BeTrue();
        duplicate.FirstError.Should().Be(IdentityErrors.AlreadyExists(login));

        var disabled = await provider.SetEnabled(created.Value.Id, false);
        disabled.IsError.Should().BeFalse();
        (await provider.FindById(created.Value.Id))!.IsEnabled.Should().BeFalse();

        var deleted = await provider.Delete(created.Value.Id);
        deleted.IsError.Should().BeFalse();
        (await provider.FindById(created.Value.Id)).Should().BeNull();

        // Deleting an already-deleted identity is idempotent for compensation.
        (await provider.Delete(created.Value.Id)).IsError.Should().BeFalse();
    }
}
