using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace OpenKoqis.Humans.Infrastructure.Kratos;

/// <summary>
/// Maps opaque web session cookie IDs to server-side Kratos session credentials in Garnet.
/// </summary>
public interface ISessionStore
{
    Task<string> CreateAsync(string sessionCredential, CancellationToken ct = default);
    Task<string?> GetAsync(string opaqueSessionId, CancellationToken ct = default);
    Task DeleteAsync(string opaqueSessionId, CancellationToken ct = default);
}

internal sealed class GarnetSessionStore(
    IConnectionMultiplexer redis,
    IOptionsMonitor<KratosOptions> options) : ISessionStore
{
    private const string KeyPrefix = "humans:session:";

    public async Task<string> CreateAsync(string sessionCredential, CancellationToken ct = default)
    {
        var opaqueId = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        var db = redis.GetDatabase();
        await db.StringSetAsync(KeyPrefix + opaqueId, sessionCredential, options.CurrentValue.SessionTtl);
        return opaqueId;
    }

    public async Task<string?> GetAsync(string opaqueSessionId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(opaqueSessionId))
            return null;

        var db = redis.GetDatabase();
        var value = await db.StringGetAsync(KeyPrefix + opaqueSessionId);
        return value.HasValue ? value.ToString() : null;
    }

    public async Task DeleteAsync(string opaqueSessionId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(opaqueSessionId))
            return;

        var db = redis.GetDatabase();
        await db.KeyDeleteAsync(KeyPrefix + opaqueSessionId);
    }
}
