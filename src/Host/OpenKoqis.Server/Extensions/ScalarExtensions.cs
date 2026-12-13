using OpenKoqis.Shared.HttpApi.Versioning;
using Scalar.AspNetCore;

namespace OpenKoqis.Server.Extensions;

/// <summary>
/// OpenAPI and Scalar API reference registration helpers for <c>OpenKoqis.Server</c>.
/// </summary>
public static class ScalarExtensions
{
    /// <summary>
    /// Maps per-version OpenAPI endpoints and the Scalar UI at <c>/api/docs</c> in Development.
    /// </summary>
    public static WebApplication AddScalar(this WebApplication app)
    {
        if (app.Environment.IsDevelopment())
        {
            var catalog = app.Services.GetRequiredService<IApiVersionCatalog>();

            app.MapOpenApi();
            app.MapScalarApiReference("/api/docs", options =>
            {
                options
                    .WithTitle("OpenKoqis API")
                    .WithTheme(ScalarTheme.DeepSpace)
                    .ShowOperationId()
                    .WithDefaultHttpClient(ScalarTarget.Node, ScalarClient.Undici)
                    .AddPreferredSecuritySchemes("Bearer");

                foreach (var descriptor in catalog.All)
                {
                    var title = descriptor.IsDeprecated
                        ? $"OpenKoqis API {descriptor.GroupName} (Deprecated)"
                        : $"OpenKoqis API {descriptor.GroupName}";

                    options.AddDocument(
                        descriptor.GroupName,
                        title,
                        isDefault: descriptor == catalog.Current);
                }
            });
        }

        return app;
    }
}
