namespace OpenKoqis.AppHost.Resources;

public static class Garnet
{
    /// <summary>
    /// Injects a Garnet resource for development.
    /// <para>
    /// Purpose of the service: Shared Redis-compatible store. Used for distributed locks.
    /// </para>
    /// </summary>
    /// <param name="resourceBuilder">The resource where connection string will be injected.</param>
    /// <param name="appBuilder">Application builder to create new Aspire resources.</param>
    /// <typeparam name="TDestination">The destination resource.</typeparam>
    /// <returns>The <see cref="IResourceBuilder{T}"/> with Garnet in chain.</returns>
    public static IResourceBuilder<TDestination> WithGarnet<TDestination>(
        this IResourceBuilder<TDestination> resourceBuilder,
        IDistributedApplicationBuilder appBuilder)
        where TDestination : IResourceWithEnvironment
        => resourceBuilder.WithReference(
            appBuilder.AddGarnet("openkoqis-cache").WithLifetime(ContainerLifetime.Persistent)
        );
}
