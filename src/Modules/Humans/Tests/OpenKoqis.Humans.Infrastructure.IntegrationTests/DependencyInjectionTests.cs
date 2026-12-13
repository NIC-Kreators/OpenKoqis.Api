using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenKoqis.Humans.Application;
using OpenKoqis.Humans.Application.Features.Roles;
using OpenKoqis.Humans.Application.Features.Users;
using OpenKoqis.Humans.Application.Persistence;
using OpenKoqis.Humans.Application.Services;
using OpenKoqis.Humans.Infrastructure.Kratos;
using OpenKoqis.Shared.Application.Security;
using OpenKoqis.Shared.Application.Services;
using OpenKoqis.Shared.Infrastructure;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests;

public class DependencyInjectionTests : HumansIntegrationTest
{
    [Test]
    public async Task StartedHost_Scope_ResolvesEveryPort()
    {
        await using var host = await Fixture.StartHostAsync();
        await using var scope = host.NewScope();
        var services = scope.ServiceProvider;

        var resolved = new object?[]
        {
            services.GetService<IHumansUnitOfWork>(),
            services.GetService<IUserRepository>(),
            services.GetService<IRoleRepository>(),
            services.GetService<IUserReadStore>(),
            services.GetService<IRoleReadStore>(),
            services.GetService<IIdentityProvider>(),
            services.GetService<IAuthFlowProvider>(),
            services.GetService<ISessionStore>(),
            services.GetService<ICallerResolver>(),
            services.GetService<ILockManager>(),
            services.GetService<IOptions<HumansOptions>>(),
        };

        resolved.Should().AllSatisfy(service => service.Should().NotBeNull());
    }

    [Test]
    public async Task ResolveKratosOptions_WithoutKratosSettings_ThrowsOptionsValidationException()
    {
        var configuration = new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{HumansInfrastructureExtensions.DatabaseConnectionStringName}"] =
                "Host=localhost;Database=unused",
            [$"ConnectionStrings:{SharedInfrastructureExtensions.CacheConnectionStringName}"] = Fixture.GarnetConnectionString,
            ["Humans:IsIdentityCreationAllowed"] = "true",
        };
        await using var services = HumansTestHost.BuildServices(configuration);
        await using var scope = services.CreateAsyncScope();

        var resolve = () => scope.ServiceProvider.GetRequiredService<IOptions<KratosOptions>>().Value;

        resolve.Should().Throw<OptionsValidationException>();
    }
}
