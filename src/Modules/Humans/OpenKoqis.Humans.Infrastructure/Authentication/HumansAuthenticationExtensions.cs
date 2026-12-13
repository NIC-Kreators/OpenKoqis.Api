using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;

namespace OpenKoqis.Humans.Infrastructure.Authentication;

/// <summary>
/// Registration of Kratos session authentication (Garnet opaque cookie for web, Bearer session token for mobile/API).
/// </summary>
public static class HumansAuthenticationExtensions
{
    /// <summary>
    /// Registers <see cref="KratosSessionAuthenticationDefaults.AuthenticationScheme"/> as the default authentication
    /// scheme. Requires <see cref="HumansInfrastructureExtensions.AddHumansInfrastructure"/>.
    /// </summary>
    public static IServiceCollection AddHumansAuthentication(this IServiceCollection services)
    {
        services
            .AddAuthentication(KratosSessionAuthenticationDefaults.AuthenticationScheme)
            .AddScheme<AuthenticationSchemeOptions, KratosSessionAuthenticationHandler>(
                KratosSessionAuthenticationDefaults.AuthenticationScheme,
                _ => { });

        return services;
    }
}
