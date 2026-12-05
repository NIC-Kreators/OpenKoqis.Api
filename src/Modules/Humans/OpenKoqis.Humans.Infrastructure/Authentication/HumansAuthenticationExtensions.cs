using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenKoqis.Humans.Infrastructure.Keycloak;

namespace OpenKoqis.Humans.Infrastructure.Authentication;

/// <summary>
/// Registration of the bearer authentication that validates the access tokens issued by the Humans Keycloak realm.
/// </summary>
public static class HumansAuthenticationExtensions
{
    /// <summary>
    /// Registers JWT bearer authentication as the default scheme, validating tokens against the Keycloak realm and
    /// accepting those issued for the OpenKoqis client. Requires
    /// <see cref="HumansInfrastructureExtensions.AddHumansInfrastructure"/>, which binds <see cref="KeycloakOptions"/>.
    /// Claims keep their original names, so the <c>sub</c> claim is the identity id.
    /// </summary>
    public static IServiceCollection AddHumansAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<KeycloakOptions>>((bearer, keycloak) =>
            {
                var options = keycloak.Value;

                bearer.Authority = $"{options.BaseUrl.AbsoluteUri.TrimEnd('/')}/realms/{Uri.EscapeDataString(options.Realm)}";
                bearer.Audience = options.ClientId;
                bearer.MapInboundClaims = false;
                bearer.RequireHttpsMetadata = options.BaseUrl.Scheme == Uri.UriSchemeHttps;
                bearer.TokenValidationParameters.NameClaimType = "preferred_username";
            });

        return services;
    }
}
