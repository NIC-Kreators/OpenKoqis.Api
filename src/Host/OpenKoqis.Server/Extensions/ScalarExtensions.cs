using Scalar.AspNetCore;

namespace OpenKoqis.Server.Extensions;

public static class ScalarExtensions
{
    public static WebApplication AddScalar(this WebApplication app)
    {
        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
            app.MapScalarApiReference("/api/docs", options =>
            {
                options
                    .WithTitle("OpenKoqis API")
                    .WithTheme(ScalarTheme.DeepSpace)
                    .ShowOperationId()
                    .WithDefaultHttpClient(ScalarTarget.Node, ScalarClient.Undici)
                    .AddPreferredSecuritySchemes("Bearer");
            });
        }

        return app;
    }
}
