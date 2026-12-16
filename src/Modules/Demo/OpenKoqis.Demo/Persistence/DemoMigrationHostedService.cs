using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace OpenKoqis.Demo.Persistence;

internal sealed class DemoMigrationHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<DemoDatabaseOptions> options,
    ILogger<DemoMigrationHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.MigrateOnStartup)
            return;

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<DemoDbContext>();

        logger.LogInformation("Applying Demo database migrations");
        await context.Database.MigrateAsync(cancellationToken);
        logger.LogInformation("Demo database migrations applied");
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
