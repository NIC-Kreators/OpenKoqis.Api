using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using OpenKoqis.Shared.HttpApi.Versioning;

namespace OpenKoqis.Shared.HttpApi.OpenApi;

/// <summary>
/// Per-version OpenAPI document setup shared by the host.
/// </summary>
public static class OpenApiExtensions
{
    private const string BearerScheme = "Bearer";

    /// <summary>
    /// Registers one OpenAPI document per advertised API version (<c>/openapi/v1.json</c>, <c>/openapi/v2.json</c>, …)
    /// with a JWT bearer security scheme on protected operations, deprecation markers, and strict group-name filtering
    /// that excludes unversioned legacy endpoints.
    /// </summary>
    public static IServiceCollection AddOpenKoqisOpenApi(
        this IServiceCollection services,
        IReadOnlyList<ApiVersionDescriptor>? versions = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var descriptors = versions ?? ApiVersions.All;

        foreach (var descriptor in descriptors)
        {
            var documentName = descriptor.GroupName;

            services.AddOpenApi(documentName, options =>
            {
                options.ShouldInclude = description =>
                    string.Equals(description.GroupName, documentName, StringComparison.Ordinal);

                options.AddDocumentTransformer((document, _, _) =>
                {
                    document.Info.Title = "OpenKoqis API";
                    document.Info.Version = documentName;

                    if (descriptor.IsDeprecated)
                    {
                        var notice = BuildDeprecationNotice(descriptor);
                        document.Info.Description = string.IsNullOrWhiteSpace(document.Info.Description)
                            ? notice
                            : $"{document.Info.Description}\n\n{notice}";
                    }

                    document.Components ??= new OpenApiComponents();
                    document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                    document.Components.SecuritySchemes[BearerScheme] = new OpenApiSecurityScheme
                    {
                        Type = SecuritySchemeType.Http,
                        Scheme = "bearer",
                        BearerFormat = "JWT",
                    };
                    return Task.CompletedTask;
                });

                options.AddOperationTransformer((operation, context, _) =>
                {
                    if (descriptor.IsDeprecated)
                    {
                        operation.Deprecated = true;
                    }

                    var metadata = context.Description.ActionDescriptor.EndpointMetadata;
                    var protectedEndpoint = metadata.Any(m => m is IAuthorizeData)
                        && !metadata.Any(m => m is IAllowAnonymous);
                    if (protectedEndpoint)
                    {
                        operation.Security ??= [];
                        operation.Security.Add(new OpenApiSecurityRequirement
                        {
                            [new OpenApiSecuritySchemeReference(BearerScheme, context.Document)] = [],
                        });
                    }

                    return Task.CompletedTask;
                });
            });
        }

        return services;
    }

    private static string BuildDeprecationNotice(ApiVersionDescriptor descriptor)
    {
        var parts = new List<string> { $"API version {descriptor.GroupName} is deprecated." };

        if (descriptor.SunsetAt is { } sunsetAt)
        {
            parts.Add($"Scheduled sunset: {sunsetAt.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} UTC.");
        }

        if (descriptor.MigrationGuide is { } guide)
        {
            parts.Add($"Migration guide: {guide}");
        }

        return string.Join(' ', parts);
    }
}
