namespace OpenKoqis.AppHost.Resources;

public static class Keycloak
{
    private const string Realm = "openkoqis";
    private const string ClientId = "openkoqis-api";

    /// <summary>
    /// Injects a Keycloak resource for development.
    /// <para>
    /// Purpose of the service: Identity Provider for complex Auth scenarios.
    /// The <c>openkoqis</c> realm is imported from <c>config/keycloak</c>; the secret of its <c>openkoqis-api</c>
    /// client is generated once, persisted, and shared by Keycloak and the destination resource.
    /// </para>
    /// </summary>
    /// <param name="resourceBuilder">The resource where connection string will be injected.</param>
    /// <param name="appBuilder">Application builder to create new Aspire resources.</param>
    /// <typeparam name="TDestination">The destination resource.</typeparam>
    /// <returns>The <see cref="IResourceBuilder{T}"/> with Keycloak in chain.</returns>
    public static IResourceBuilder<TDestination> WithKeycloak<TDestination>(
        this IResourceBuilder<TDestination> resourceBuilder,
        IDistributedApplicationBuilder appBuilder)
        where TDestination : IResourceWithEnvironment, IResourceWithWaitSupport
    {
        var clientSecret = appBuilder.AddParameter(
            "keycloak-client-secret",
            new GenerateParameterDefault { MinLength = 32, Special = false },
            secret: true,
            persist: true);

        var keycloak = appBuilder
            .AddKeycloak("openkoqis-keycloak")
            .WithRealmImport("./config/keycloak")
            .WithEnvironment("OPENKOQIS_API_CLIENT_SECRET", clientSecret);

        return resourceBuilder
            .WithReference(keycloak)
            .WaitFor(keycloak)
            .WithEnvironment("Humans__Keycloak__BaseUrl", keycloak.GetEndpoint("http"))
            .WithEnvironment("Humans__Keycloak__Realm", Realm)
            .WithEnvironment("Humans__Keycloak__ClientId", ClientId)
            .WithEnvironment("Humans__Keycloak__ClientSecret", clientSecret);
    }
}
