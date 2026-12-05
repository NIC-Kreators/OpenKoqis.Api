using AwesomeAssertions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenKoqis.Humans.Infrastructure.Authentication;
using OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;
using OpenKoqis.Humans.Infrastructure.Keycloak;
using OpenKoqis.Shared.Infrastructure;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Authentication;

public class HumansAuthenticationTests : HumansIntegrationTest
{
    /// <summary>
    /// The bearer scheme is configured from the Keycloak settings: realm authority, client audience, unmapped claims.
    /// </summary>
    [Test]
    public async Task AddHumansAuthentication_WithKeycloakSettings_ConfiguresJwtBearer()
    {
        // Arrange
        var keycloak = Fixture.KeycloakOptions;
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{HumansInfrastructureExtensions.DatabaseConnectionStringName}"] = "Host=localhost;Database=unused",
            [$"ConnectionStrings:{SharedInfrastructureExtensions.CacheConnectionStringName}"] = Fixture.GarnetConnectionString,
            [$"{KeycloakOptions.SectionName}:BaseUrl"] = keycloak.BaseUrl.ToString(),
            [$"{KeycloakOptions.SectionName}:Realm"] = keycloak.Realm,
            [$"{KeycloakOptions.SectionName}:ClientId"] = keycloak.ClientId,
            [$"{KeycloakOptions.SectionName}:ClientSecret"] = keycloak.ClientSecret,
        }).Build();

        var services = new ServiceCollection().AddLogging();
        services.AddHumansInfrastructure(config);
        services.AddHumansAuthentication();
        await using var provider = services.BuildServiceProvider();

        // Act
        var bearer = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);

        // Assert
        bearer.Authority.Should().Be($"{keycloak.BaseUrl.ToString().TrimEnd('/')}/realms/{keycloak.Realm}");
        bearer.Audience.Should().Be(keycloak.ClientId);
        bearer.MapInboundClaims.Should().BeFalse();
        bearer.RequireHttpsMetadata.Should().BeFalse();
        bearer.TokenValidationParameters.NameClaimType.Should().Be("preferred_username");
    }
}
