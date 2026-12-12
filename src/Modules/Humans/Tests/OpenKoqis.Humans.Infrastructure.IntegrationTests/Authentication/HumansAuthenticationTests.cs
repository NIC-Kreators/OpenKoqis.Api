using AwesomeAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Humans.Infrastructure.Authentication;
using OpenKoqis.Humans.Infrastructure.Kratos;
using OpenKoqis.Shared.Infrastructure;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Authentication;

public class HumansAuthenticationTests : HumansIntegrationTest
{
    [Test]
    public async Task AddHumansAuthentication_RegistersKratosSessionAsDefaultScheme()
    {
        var kratos = Fixture.KratosOptions;
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{HumansInfrastructureExtensions.DatabaseConnectionStringName}"] = "Host=localhost;Database=unused",
            [$"ConnectionStrings:{SharedInfrastructureExtensions.CacheConnectionStringName}"] = Fixture.GarnetConnectionString,
            [$"{KratosOptions.SectionName}:PublicUrl"] = kratos.PublicUrl.ToString(),
            [$"{KratosOptions.SectionName}:AdminUrl"] = kratos.AdminUrl.ToString(),
        }).Build();

        var services = new ServiceCollection().AddLogging();
        services.AddSharedInfrastructure(config);
        services.AddHumansInfrastructure(config);
        services.AddHumansAuthentication();
        await using var provider = services.BuildServiceProvider();

        var schemeProvider = provider.GetRequiredService<IAuthenticationSchemeProvider>();
        var defaultScheme = await schemeProvider.GetDefaultAuthenticateSchemeAsync();

        defaultScheme.Should().NotBeNull();
        defaultScheme!.Name.Should().Be(KratosSessionAuthenticationDefaults.AuthenticationScheme);
    }
}
