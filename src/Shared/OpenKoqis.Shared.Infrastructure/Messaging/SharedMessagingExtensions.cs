using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenKoqis.Shared.Application.Events;
using Wolverine;

namespace OpenKoqis.Shared.Infrastructure.Messaging;

/// <summary>
/// Shared Wolverine messaging configuration for the modular monolith.
/// </summary>
public static class SharedMessagingExtensions
{
    /// <summary>
    /// Configures Wolverine as the shared domain/integration event bus (in Wolverine 7+, every handler type runs in
    /// its own isolated local queue by default) and registers <see cref="IDomainEventPublisher"/>.
    /// </summary>
    public static IHostBuilder UseSharedMessaging(
        this IHostBuilder hostBuilder,
        Action<WolverineOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(hostBuilder);

        hostBuilder.ConfigureServices((_, services) =>
        {
            services.AddScoped<IDomainEventPublisher, WolverineDomainEventPublisher>();
        });

        return hostBuilder.UseWolverine(opts =>
        {
            configure?.Invoke(opts);
        });
    }
}
