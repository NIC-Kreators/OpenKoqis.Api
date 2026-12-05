using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenKoqis.Humans.Application;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;
using OpenKoqis.Shared.Application.Security;
using OpenKoqis.Shared.Application.Services;
using OpenKoqis.Shared.Infrastructure;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests;

public class DependencyInjectionTests : HumansIntegrationTest
{
    /// <summary>
    /// A scope of a started host resolves every port of the Humans module, the lock manager and the Humans options.
    /// </summary>
    [Test]
    public async Task StartedHost_Scope_ResolvesEveryPort()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var services = scope.ServiceProvider;

        // Act
        var resolved = new object?[]
        {
            services.GetService<IHumansUnitOfWork>(),
            services.GetService<IUserRepository>(),
            services.GetService<IRoleRepository>(),
            services.GetService<IUserReadStore>(),
            services.GetService<IRoleReadStore>(),
            services.GetService<IIdentityProvider>(),
            services.GetService<IAccessProjection>(),
            services.GetService<ICallerResolver>(),
            services.GetService<ILockManager>(),
            services.GetService<IOptions<HumansOptions>>(),
        };

        // Assert
        resolved.Should().AllSatisfy(service => service.Should().NotBeNull());
    }

    /// <summary>
    /// Without any Humans:Keycloak setting, resolving the identity provider throws OptionsValidationException.
    /// </summary>
    [Test]
    public async Task ResolveIdentityProvider_WithoutKeycloakSettings_ThrowsOptionsValidationException()
    {
        // Arrange
        var configuration = new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{HumansInfrastructureExtensions.DatabaseConnectionStringName}"] =
                "Host=localhost;Database=unused",
            [$"ConnectionStrings:{SharedInfrastructureExtensions.CacheConnectionStringName}"] = Fixture.GarnetConnectionString,
            ["Humans:IsIdentityCreationAllowed"] = "true",
        };
        await using var services = HumansTestHost.BuildServices(configuration);
        await using var scope = services.CreateAsyncScope();

        // Act
        var resolve = () => scope.ServiceProvider.GetRequiredService<IIdentityProvider>();

        // Assert
        resolve.Should().Throw<OptionsValidationException>();
    }
}
