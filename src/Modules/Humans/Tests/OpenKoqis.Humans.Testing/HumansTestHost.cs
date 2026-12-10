using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenKoqis.Humans.Infrastructure;
using OpenKoqis.Humans.Infrastructure.Persistence;
using OpenKoqis.Shared.Infrastructure;

namespace OpenKoqis.Humans.Testing;

/// <summary>
/// The Humans infrastructure as the host registers it, on a database of its own that is migrated on start.
/// </summary>
/// <remarks>
/// A scope is one unit of work, as one request would be. Arrange in one scope and assert in another, so that what is
/// asserted comes from the database rather than from the change tracker.
/// </remarks>
public sealed class HumansTestHost : IAsyncDisposable
{
    private readonly ServiceProvider _services;

    private HumansTestHost(ServiceProvider services)
    {
        _services = services;
    }

    public IServiceProvider Services => _services;

    /// <summary>
    /// Builds the service provider from <see cref="HumansInfrastructureExtensions.AddHumansInfrastructure"/> and
    /// <see cref="SharedInfrastructureExtensions.AddSharedInfrastructure"/> without starting anything.
    /// </summary>
    public static ServiceProvider BuildServices(IDictionary<string, string?> configuration)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(configuration).Build();

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(config);

        services.AddHumansInfrastructure(config);
        services.AddSharedInfrastructure(config);

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
    }

    public static async Task<HumansTestHost> StartAsync(IDictionary<string, string?> configuration)
    {
        var services = BuildServices(configuration);

        await using (var scope = services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<HumansDbContext>().Database.MigrateAsync();

        return new HumansTestHost(services);
    }

    public AsyncServiceScope NewScope() => _services.CreateAsyncScope();

    /// <summary>
    /// Creates <typeparamref name="T"/>, e.g. a command handler, from the services of <paramref name="scope"/>.
    /// </summary>
    public static T Create<T>(AsyncServiceScope scope) => ActivatorUtilities.CreateInstance<T>(scope.ServiceProvider);

    public ValueTask DisposeAsync() => _services.DisposeAsync();
}
