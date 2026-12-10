using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace OpenKoqis.Shared.HttpApi.OpenApi;

/// <summary>
/// OpenAPI document setup shared by the host.
/// </summary>
public static class OpenApiExtensions
{
    private const string BearerScheme = "Bearer";

    /// <summary>
    /// Registers the OpenAPI document with a JWT bearer security scheme, required on every operation whose endpoint
    /// is protected by authorization.
    /// </summary>
    public static IServiceCollection AddOpenKoqisOpenApi(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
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

        return services;
    }
}
