using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace OpenKoqis.Humans.Infrastructure.Kratos;

internal sealed record BrowserFlowState(string CsrfToken, string CookieHeader);

/// <summary>
/// Stores short-lived Kratos flow state (browser CSRF/cookies for passkey flows, OIDC exchange init codes)
/// in Garnet so multi-replica API deployments handle multi-step ceremonies seamlessly.
/// </summary>
internal sealed class GarnetFlowStateStore(
    IConnectionMultiplexer redis,
    IOptionsMonitor<KratosOptions> options)
{
    private const string FlowPrefix = "humans:kratos-flow:";
    private const string OidcPrefix = "humans:kratos-oidc:";

    public async Task SaveBrowserFlowAsync(string flowId, BrowserFlowState state)
    {
        var db = redis.GetDatabase();
        var json = JsonSerializer.Serialize(state);
        await db.StringSetAsync(FlowPrefix + flowId, json, options.CurrentValue.EphemeralFlowTtl);
    }

    public async Task<BrowserFlowState?> TakeBrowserFlowAsync(string flowId)
    {
        var db = redis.GetDatabase();
        var key = (RedisKey)(FlowPrefix + flowId);
        var value = await db.StringGetDeleteAsync(key);
        if (!value.HasValue)
            return null;

        return JsonSerializer.Deserialize<BrowserFlowState>(value.ToString());
    }

    public async Task<string> SaveOidcInitCodeAsync(string initCode)
    {
        var stateId = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        var db = redis.GetDatabase();
        await db.StringSetAsync(OidcPrefix + stateId, initCode, options.CurrentValue.EphemeralFlowTtl);
        return stateId;
    }

    public async Task<string?> TakeOidcInitCodeAsync(string stateId)
    {
        var db = redis.GetDatabase();
        var key = (RedisKey)(OidcPrefix + stateId);
        var value = await db.StringGetDeleteAsync(key);
        return value.HasValue ? value.ToString() : null;
    }
}
