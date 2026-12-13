using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Shared.Application.Services;
using OpenKoqis.Shared.Infrastructure.IntegrationTests.Fixtures;

namespace OpenKoqis.Shared.Infrastructure.IntegrationTests.Locks;

public class RedisLockManagerTests : LockManagerTest
{
    private static readonly TimeSpan LongTtl = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ShortTtl = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ExpiryWait = TimeSpan.FromMilliseconds(1500);

    /// <summary>
    /// Acquiring a free key returns an owner token, and a second acquisition of the held key returns null.
    /// </summary>
    [Test]
    public async Task AcquireLock_FreeKey_ReturnsTokenAndSecondAcquireReturnsNull()
    {
        // Arrange
        await using var services = Fixture.BuildServices();
        var locks = services.GetRequiredService<ILockManager>();
        var key = UniqueKey();

        // Act
        var first = await locks.AcquireLockAsync(key, LongTtl);
        var second = await locks.AcquireLockAsync(key, LongTtl);

        // Assert
        first.Should().NotBeNull();
        second.Should().BeNull();
    }

    /// <summary>
    /// Releasing with the owner token returns true and frees the key for a new acquisition.
    /// </summary>
    [Test]
    public async Task ReleaseLock_OwnerToken_ReturnsTrueAndKeyCanBeAcquiredAgain()
    {
        // Arrange
        await using var services = Fixture.BuildServices();
        var locks = services.GetRequiredService<ILockManager>();
        var key = UniqueKey();
        var token = await locks.AcquireLockAsync(key, LongTtl);

        // Act
        var released = await locks.ReleaseLockAsync(key, token!.Value);
        var reacquired = await locks.AcquireLockAsync(key, LongTtl);

        // Assert
        released.Should().BeTrue();
        reacquired.Should().NotBeNull();
        (reacquired == token).Should().BeFalse();
    }

    /// <summary>
    /// Releasing with a token that does not own the lock returns false and leaves the lock held.
    /// </summary>
    [Test]
    public async Task ReleaseLock_ForeignToken_ReturnsFalseAndLockStaysHeld()
    {
        // Arrange
        await using var services = Fixture.BuildServices();
        var locks = services.GetRequiredService<ILockManager>();
        var key = UniqueKey();
        await locks.AcquireLockAsync(key, LongTtl);

        // Act
        var released = await locks.ReleaseLockAsync(key, Guid.NewGuid());
        var acquired = await locks.AcquireLockAsync(key, LongTtl);

        // Assert
        released.Should().BeFalse();
        acquired.Should().BeNull();
    }

    /// <summary>
    /// An expired lock can be taken by a new owner, and the previous owner's release returns false without
    /// freeing the new owner's lock.
    /// </summary>
    [Test]
    public async Task ReleaseLock_ExpiredOwnerAfterNewOwnerAcquired_ReturnsFalseAndKeepsNewOwnersLock()
    {
        // Arrange
        await using var services = Fixture.BuildServices();
        var locks = services.GetRequiredService<ILockManager>();
        var key = UniqueKey();
        var firstToken = await locks.AcquireLockAsync(key, ShortTtl);
        await Task.Delay(ExpiryWait);
        var secondToken = await locks.AcquireLockAsync(key, LongTtl);

        // Act
        var releasedByFirst = await locks.ReleaseLockAsync(key, firstToken!.Value);
        var acquiredWhileHeld = await locks.AcquireLockAsync(key, LongTtl);
        var releasedBySecond = await locks.ReleaseLockAsync(key, secondToken!.Value);

        // Assert
        secondToken.Should().NotBeNull();
        releasedByFirst.Should().BeFalse();
        acquiredWhileHeld.Should().BeNull();
        releasedBySecond.Should().BeTrue();
    }

    /// <summary>
    /// A null ttl applies the configured Locks:DefaultTtl, after which the lock can be acquired again.
    /// </summary>
    [Test]
    public async Task AcquireLock_NullTtl_AppliesConfiguredDefaultTtl()
    {
        // Arrange
        await using var services = Fixture.BuildServices(c => c["Locks:DefaultTtl"] = "00:00:01");
        var locks = services.GetRequiredService<ILockManager>();
        var key = UniqueKey();

        // Act
        var first = await locks.AcquireLockAsync(key, ttl: null);
        await Task.Delay(ExpiryWait);
        var afterExpiry = await locks.AcquireLockAsync(key, ttl: null);

        // Assert
        first.Should().NotBeNull();
        afterExpiry.Should().NotBeNull();
    }

    /// <summary>
    /// With the default configuration, a lock acquired with a null ttl is still held right after acquisition.
    /// </summary>
    [Test]
    public async Task AcquireLock_NullTtlWithDefaultConfiguration_LockIsHeldRightAfterAcquisition()
    {
        // Arrange
        await using var services = Fixture.BuildServices();
        var locks = services.GetRequiredService<ILockManager>();
        var key = UniqueKey();
        await locks.AcquireLockAsync(key, ttl: null);

        // Act
        var second = await locks.AcquireLockAsync(key, ttl: null);

        // Assert
        second.Should().BeNull();
    }

    /// <summary>
    /// Locks on different keys are independent of each other.
    /// </summary>
    [Test]
    public async Task AcquireLock_DifferentKeys_AreIndependent()
    {
        // Arrange
        await using var services = Fixture.BuildServices();
        var locks = services.GetRequiredService<ILockManager>();
        var firstKey = UniqueKey();
        var secondKey = UniqueKey();

        // Act
        var first = await locks.AcquireLockAsync(firstKey, LongTtl);
        var second = await locks.AcquireLockAsync(secondKey, LongTtl);
        var releasedFirst = await locks.ReleaseLockAsync(firstKey, first!.Value);
        var secondStillHeld = await locks.AcquireLockAsync(secondKey, LongTtl);

        // Assert
        first.Should().NotBeNull();
        second.Should().NotBeNull();
        releasedFirst.Should().BeTrue();
        secondStillHeld.Should().BeNull();
    }

    /// <summary>
    /// Of many concurrent acquisitions of one key, exactly one succeeds.
    /// </summary>
    [Test]
    public async Task AcquireLock_ConcurrentAcquisitionsOfOneKey_ExactlyOneSucceeds()
    {
        // Arrange
        await using var services = Fixture.BuildServices();
        var locks = services.GetRequiredService<ILockManager>();
        var key = UniqueKey();

        // Act
        var tokens = await Task.WhenAll(
            Enumerable.Range(0, 20).Select(_ => locks.AcquireLockAsync(key, LongTtl)));

        // Assert
        tokens.Count(t => t is not null).Should().Be(1);
    }

    /// <summary>
    /// Releasing a key that was never acquired returns false.
    /// </summary>
    [Test]
    public async Task ReleaseLock_NeverAcquiredKey_ReturnsFalse()
    {
        // Arrange
        await using var services = Fixture.BuildServices();
        var locks = services.GetRequiredService<ILockManager>();

        // Act
        var released = await locks.ReleaseLockAsync(UniqueKey(), Guid.NewGuid());

        // Assert
        released.Should().BeFalse();
    }
}
