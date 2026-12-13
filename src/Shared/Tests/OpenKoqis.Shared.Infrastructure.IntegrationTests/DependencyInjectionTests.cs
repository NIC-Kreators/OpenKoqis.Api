using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Shared.Application.Services;
using OpenKoqis.Shared.Infrastructure.IntegrationTests.Fixtures;

namespace OpenKoqis.Shared.Infrastructure.IntegrationTests;

public class DependencyInjectionTests : LockManagerTest
{
    /// <summary>
    /// AddSharedInfrastructure registers a resolvable lock manager.
    /// </summary>
    [Test]
    public async Task AddSharedInfrastructure_WithCacheConnectionString_ResolvesLockManager()
    {
        // Arrange
        await using var services = Fixture.BuildServices();

        // Act
        var locks = services.GetService<ILockManager>();

        // Assert
        locks.Should().NotBeNull();
    }

    /// <summary>
    /// Resolving the lock manager without the cache connection string throws InvalidOperationException.
    /// </summary>
    [Test]
    public async Task ResolveLockManager_WithoutCacheConnectionString_ThrowsInvalidOperationException()
    {
        // Arrange
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSharedInfrastructure(config)
            .BuildServiceProvider();

        // Act
        var resolve = () => services.GetRequiredService<ILockManager>();

        // Assert
        resolve.Should().Throw<InvalidOperationException>();
    }
}
