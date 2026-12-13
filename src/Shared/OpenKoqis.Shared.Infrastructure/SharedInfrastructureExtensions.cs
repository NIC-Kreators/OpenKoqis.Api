using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Shared.Application.Services;
using OpenKoqis.Shared.Infrastructure.Locks;
using StackExchange.Redis;

namespace OpenKoqis.Shared.Infrastructure;

/// <summary>
/// Registration of the infrastructure shared by all modules.
/// </summary>
public static class SharedInfrastructureExtensions
{
    public const string CacheConnectionStringName = "openkoqis-cache";

    /// <summary>
    /// Registers the Redis connection and the distributed lock manager.
    /// </summary>
    public static IServiceCollection AddSharedInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<LockOptions>().Bind(configuration.GetSection(LockOptions.SectionName));

        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var connectionString = configuration.GetConnectionString(CacheConnectionStringName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    $"Connection string '{CacheConnectionStringName}' is not configured.");
            }

            return ConnectionMultiplexer.Connect(connectionString);
        });
        services.AddSingleton<ILockManager, RedisLockManager>();

        return services;
    }
}
