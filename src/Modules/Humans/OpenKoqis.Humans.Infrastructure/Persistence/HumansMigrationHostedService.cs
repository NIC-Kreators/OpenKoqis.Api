using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace OpenKoqis.Humans.Infrastructure.Persistence;

/// <summary>
/// Applies the pending migrations of the Humans database on host start when
/// <see cref="HumansDatabaseOptions.MigrateOnStartup"/> is set. A failing migration fails the start.
/// </summary>
internal sealed class HumansMigrationHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<HumansDatabaseOptions> options,
    ILogger<HumansMigrationHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.MigrateOnStartup)
            return;

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<HumansDbContext>();

        logger.LogInformation("Applying Humans database migrations");
        await context.Database.MigrateAsync(cancellationToken);
        logger.LogInformation("Humans database migrations applied");
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
