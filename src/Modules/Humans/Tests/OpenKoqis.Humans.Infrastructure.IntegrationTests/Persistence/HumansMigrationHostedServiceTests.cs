using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;
using OpenKoqis.Humans.Infrastructure.Persistence;

namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Persistence;

public class HumansMigrationHostedServiceTests : HumansIntegrationTest
{
    private static HumansMigrationHostedService ServiceOf(IServiceScopeFactory scopeFactory, bool migrateOnStartup)
        => new(
            scopeFactory,
            Options.Create(new HumansDatabaseOptions { MigrateOnStartup = migrateOnStartup }),
            NullLogger<HumansMigrationHostedService>.Instance);

    /// <summary>
    /// With MigrateOnStartup off, starting the service never creates a scope.
    /// </summary>
    [Test]
    public async Task StartAsync_MigrateOnStartupOff_DoesNotTouchTheDatabase()
    {
        // Arrange
        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        var service = ServiceOf(scopeFactory, migrateOnStartup: false);

        // Act
        await service.StartAsync(CancellationToken.None);

        // Assert
        scopeFactory.ReceivedCalls().Should().BeEmpty();
    }

    /// <summary>
    /// With MigrateOnStartup on, starting the service leaves the database without pending migrations.
    /// </summary>
    [Test]
    public async Task StartAsync_MigrateOnStartupOn_LeavesNoPendingMigrations()
    {
        // Arrange
        await using var host = await Fixture.StartHostAsync();
        var service = ServiceOf(host.Services.GetRequiredService<IServiceScopeFactory>(), migrateOnStartup: true);

        // Act
        await service.StartAsync(CancellationToken.None);

        // Assert
        await using var scope = host.NewScope();
        var context = scope.ServiceProvider.GetRequiredService<HumansDbContext>();
        (await context.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
    }
}
