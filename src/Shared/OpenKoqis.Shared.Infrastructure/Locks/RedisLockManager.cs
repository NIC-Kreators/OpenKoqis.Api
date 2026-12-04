using Microsoft.Extensions.Options;
using OpenKoqis.Shared.Application.Services;
using StackExchange.Redis;

namespace OpenKoqis.Shared.Infrastructure.Locks;

/// <summary>
/// <see cref="ILockManager"/> backed by a Redis-compatible store.
/// </summary>
internal sealed class RedisLockManager(IConnectionMultiplexer redis, IOptionsMonitor<LockOptions> options) : ILockManager
{
    public const string KeyPrefix = "openkoqis:lock:";

    private readonly IConnectionMultiplexer _redis = redis;
    private readonly IOptionsMonitor<LockOptions> _options = options;

    public Task<Guid?> AcquireLockAsync(string key, TimeSpan? ttl = null, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<bool> ReleaseLockAsync(string key, Guid ownerToken, CancellationToken ct = default)
        => throw new NotImplementedException();
}
