using OpenKoqis.Shared.HttpApi.Versioning;
using Scalar.AspNetCore;

namespace OpenKoqis.Server.Extensions;

public static class ScalarExtensions
{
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
