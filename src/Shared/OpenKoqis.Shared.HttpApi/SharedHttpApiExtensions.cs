using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenKoqis.Shared.HttpApi.Authorization;
using OpenKoqis.Shared.HttpApi.Localization;
using OpenKoqis.Shared.HttpApi.Resources;
using OpenKoqis.Shared.HttpApi.Versioning;

namespace OpenKoqis.Shared.HttpApi;

/// <summary>
/// Registration of the HTTP plumbing shared by every module.
/// </summary>
public static class SharedHttpApiExtensions
{
    /// <summary>
    /// Registers the HTTP context accessor, problem details, strict JSON nullability, authorization, the caller
    /// authorization handler, request localization, API versioning, and the shared error catalog.
    /// </summary>
    public static IServiceCollection AddSharedHttpApiSettings(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpContextAccessor();
        services.AddProblemDetails(options =>
            options.CustomizeProblemDetails = ApiVersionProblemDetailsCustomizer.Customize);
        services.ConfigureHttpJsonOptions(options => options.SerializerOptions.RespectNullableAnnotations = true);
        services.AddAuthorization();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IAuthorizationHandler, CallerAuthorizationHandler>());

        services.Configure<RequestLocalizationOptions>(options =>
        {
            var supported = SupportedCultures.All.Select(CultureInfo.GetCultureInfo).ToList();
            options.DefaultRequestCulture = new RequestCulture(SupportedCultures.Default);
            options.SupportedCultures = supported;
            options.SupportedUICultures = supported;
            options.RequestCultureProviders = [new AcceptLanguageHeaderRequestCultureProvider()];
            options.ApplyCurrentCultureToResponseHeaders = true;
        });

        services.AddErrorLocalization<SharedErrors>();
        services.AddOpenKoqisApiVersioning();

        return services;
    }
}
