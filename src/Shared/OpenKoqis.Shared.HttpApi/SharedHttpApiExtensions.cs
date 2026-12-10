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
    /// Registers the HTTP context accessor, problem details, strict JSON nullability, authorization, and the caller
    /// authorization handler.
    /// </summary>
    public static IServiceCollection AddSharedHttpApiSettings(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpContextAccessor();
        services.AddProblemDetails();
        services.ConfigureHttpJsonOptions(options => options.SerializerOptions.RespectNullableAnnotations = true);
        services.AddAuthorization();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IAuthorizationHandler, CallerAuthorizationHandler>());

        return services;
    }
}
