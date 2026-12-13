using Asp.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace OpenKoqis.Shared.HttpApi.Versioning;

/// <summary>
/// Registers OpenKoqis's unified API versioning services and deprecation/sunset policies.
/// </summary>
public static class ApiVersioningExtensions
{
    /// <summary>
    /// Configures URL-segment API versioning (<c>/api/v{version:apiVersion}/...</c>), response version headers,
    /// RFC 9745/8594 deprecation &amp; sunset policies, and ApiExplorer metadata.
    /// </summary>
    public static IServiceCollection AddOpenKoqisApiVersioning(
        this IServiceCollection services,
        IReadOnlyList<ApiVersionDescriptor>? versions = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var catalog = new ApiVersionCatalog(versions ?? ApiVersions.All);
        services.Replace(ServiceDescriptor.Singleton<IApiVersionCatalog>(catalog));

        services
            .AddApiVersioning(options =>
            {
                options.DefaultApiVersion = catalog.Current.Version;
                options.AssumeDefaultVersionWhenUnspecified = false;
                options.ReportApiVersions = true;
                options.ApiVersionReader = new UrlSegmentApiVersionReader();

                foreach (var descriptor in catalog.All)
                {
                    if (descriptor.DeprecatedAt is { } deprecatedAt)
                    {
                        var deprecation = options.Policies
                            .Deprecate(descriptor.Version)
                            .Effective(deprecatedAt);

                        if (descriptor.MigrationGuide is { } migrationGuide)
                        {
                            deprecation
                                .Link(migrationGuide)
                                .Title("Migration Guide")
                                .Type("text/html");
                        }
                    }

                    if (descriptor.SunsetAt is { } sunsetAt)
                    {
                        var sunset = options.Policies
                            .Sunset(descriptor.Version)
                            .Effective(sunsetAt);

                        if (descriptor.MigrationGuide is { } migrationGuide)
                        {
                            sunset
                                .Link(migrationGuide)
                                .Title("Migration Guide")
                                .Type("text/html");
                        }
                    }
                }
            })
            .AddApiExplorer(options =>
            {
                options.GroupNameFormat = "'v'V";
                options.SubstituteApiVersionInUrl = true;
            });

        return services;
    }
}
