namespace OpenKoqis.Server.Extensions;

/// <summary>
/// CORS registration helpers for <c>OpenKoqis.Server</c>.
/// </summary>
public static class CorsExtensions
{
    /// <summary>
    /// Registers the default CORS policy from <c>Cors:AllowedOrigins</c>, enabling credentials for configured origins.
    /// </summary>
    public static IServiceCollection AddOpenKoqisCors(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var allowedOrigins = (configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
            .Where(origin => !string.IsNullOrWhiteSpace(origin))
            .Select(origin => origin.Trim().TrimEnd('/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy =>
            {
                if (allowedOrigins.Length == 0)
                    return;

                policy
                    .WithOrigins(allowedOrigins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });
        });

        return services;
    }
}
