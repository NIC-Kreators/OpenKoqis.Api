using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TUnit.Core.Interfaces;

namespace OpenKoqis.Shared.Infrastructure.IntegrationTests.Fixtures;

/// <summary>
/// A Garnet container shared by the test session; tests keep apart through unique lock keys.
/// </summary>
public sealed class GarnetFixture : IAsyncInitializer, IAsyncDisposable
{
    /// <summary>
    /// The image the Aspire AppHost starts in development.
    /// </summary>
    private const string Image = "ghcr.io/microsoft/garnet:1.0";

    private const int Port = 6379;

    private readonly IContainer _garnet = new ContainerBuilder(Image)
        .WithPortBinding(Port, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Ready to accept connections"))
        .Build();

    public string ConnectionString => $"{_garnet.Hostname}:{_garnet.GetMappedPublicPort(Port)}";

    public Task InitializeAsync() => _garnet.StartAsync();

    /// <summary>
    /// Builds the services <see cref="SharedInfrastructureExtensions.AddSharedInfrastructure"/> registers, pointed at
    /// this container. <paramref name="configure"/> overrides configuration keys, e.g. <c>Locks:DefaultTtl</c>.
    /// </summary>
    public ServiceProvider BuildServices(Action<IDictionary<string, string?>>? configure = null)
    {
        var configuration = new Dictionary<string, string?>
        {
            [$"ConnectionStrings:{SharedInfrastructureExtensions.CacheConnectionStringName}"] = ConnectionString,
        };

        configure?.Invoke(configuration);

        var config = new ConfigurationBuilder().AddInMemoryCollection(configuration).Build();

        return new ServiceCollection()
            .AddLogging()
            .AddSharedInfrastructure(config)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    public ValueTask DisposeAsync() => _garnet.DisposeAsync();
}
