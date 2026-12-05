using Microsoft.Extensions.Options;
using OpenKoqis.Shared.Application.Services;
using StackExchange.Redis;

namespace OpenKoqis.Shared.Infrastructure.Locks;

/// <summary>
/// <see cref="ILockManager"/> backed by a Redis-compatible store. A lock is a single key holding the owner token,
/// set with NX and a TTL; release deletes the key only while it still holds the caller's token.
/// </summary>
internal sealed class RedisLockManager(IConnectionMultiplexer redis, IOptionsMonitor<LockOptions> options) : ILockManager
{
    public const string KeyPrefix = "openkoqis:lock:";

    private readonly IConnectionMultiplexer _redis = redis;
    private readonly IOptionsMonitor<LockOptions> _options = options;

    /// <summary>
    /// Takes the lock under a fresh owner token. Throws <see cref="ArgumentOutOfRangeException"/> when the
    /// effective ttl is zero or negative, and propagates store failures.
    /// </summary>
    public async Task<Guid?> AcquireLockAsync(string key, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        var effectiveTtl = ttl ?? _options.CurrentValue.DefaultTtl;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(effectiveTtl, TimeSpan.Zero, nameof(ttl));
        ct.ThrowIfCancellationRequested();

        var token = Guid.NewGuid();
        var taken = await _redis.GetDatabase()
            .LockTakeAsync(KeyPrefix + key, token.ToString(), effectiveTtl)
            .ConfigureAwait(false);

        return taken ? token : null;
    }

    /// <summary>
    /// Deletes the lock only if it still holds <paramref name="ownerToken"/>; returns <c>false</c> otherwise.
    /// Propagates store failures.
    /// </summary>
    public async Task<bool> ReleaseLockAsync(string key, Guid ownerToken, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        return await _redis.GetDatabase()
            .LockReleaseAsync(KeyPrefix + key, ownerToken.ToString())
            .ConfigureAwait(false);
    }
}
