using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenKoqis.Shared.HttpApi.Authorization;

namespace OpenKoqis.Shared.HttpApi;

/// <summary>
/// Registration of the HTTP plumbing shared by every module.
/// </summary>
public static class SharedHttpApiExtensions
{
    /// <summary>
    /// Registers the HTTP context accessor, problem details, authorization, and the caller authorization handler.
    /// </summary>
    public static IServiceCollection AddSharedHttpApi(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpContextAccessor();
        services.AddProblemDetails();
        services.AddAuthorization();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IAuthorizationHandler, CallerAuthorizationHandler>());

        return services;
    }
}
