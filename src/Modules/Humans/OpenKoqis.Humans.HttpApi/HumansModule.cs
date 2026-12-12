using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenKoqis.Humans.Application.Authorization;
using OpenKoqis.Humans.HttpApi.Endpoints.V1;
using OpenKoqis.Humans.HttpApi.Resources;
using OpenKoqis.Humans.HttpApi.RootSetup;
using OpenKoqis.Humans.Infrastructure;
using OpenKoqis.Humans.Infrastructure.Authentication;
using OpenKoqis.Humans.Infrastructure.Kratos;
using OpenKoqis.Shared.HttpApi.Localization;
using OpenKoqis.Shared.HttpApi.Routing;
using OpenKoqis.Shared.Kernel.Access;

namespace OpenKoqis.Humans.HttpApi;

/// <summary>
/// Entry point of the Humans module: service registration and endpoint mapping.
/// </summary>
public static class HumansModule
{
    /// <summary>
    /// Registers the Humans infrastructure, its resource catalog, bearer authentication, and the root setup token.
    /// </summary>
    public static IServiceCollection AddHumans(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddHumansInfrastructure(configuration);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IResourceCatalog, HumansResourceCatalog>());
        services.AddErrorLocalization<HumansErrors>();

        services.AddHumansAuthentication();

        services.AddOptions<RootSetupOptions>().BindConfiguration(RootSetupOptions.SectionName);
        services.AddSingleton<RootSetupToken>();
        services.AddHostedService<RootSetupHostedService>();

        return services;
    }

    /// <summary>
    /// Maps the Humans endpoints under <c>/api/v1</c>.
    /// </summary>
    public static IEndpointRouteBuilder MapHumans(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var api = endpoints.MapApiV1();

        api.MapAuthEndpoints();
        api.MapUserEndpoints();
        api.MapRoleEndpoints();
        api.MapIdentityEndpoints();
        api.MapResourceEndpoints();

        // Forward strictly the external OIDC callback path to internal Kratos.
        endpoints.MapMethods(
                "/self-service/methods/oidc/callback/{provider}",
                ["GET", "POST"],
                (string provider, HttpContext httpContext, KratosOidcCallbackProxy proxy, CancellationToken ct) =>
                    proxy.ForwardAsync(provider, httpContext, ct))
            .AllowAnonymous()
            .ExcludeFromDescription();

        return endpoints;
    }
}
