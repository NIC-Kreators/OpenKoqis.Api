namespace OpenKoqis.AppHost.Resources;

public static class Postgres
{
    /// <summary>
    /// Injects a PostgreSQL resource for development and returns the server builder so other resources
    /// (such as Ory Kratos) can share the same Postgres instance with their own database.
    /// </summary>
    public static IResourceBuilder<TDestination> WithPostgres<TDestination>(
        this IResourceBuilder<TDestination> resourceBuilder,
        IDistributedApplicationBuilder appBuilder,
        out IResourceBuilder<PostgresServerResource> server)
        where TDestination : IResourceWithEnvironment, IResourceWithWaitSupport
    {
        var postgresUsername = appBuilder.AddParameter("postgres-username");
        var postgresPassword = appBuilder.AddParameter("postgres-password", secret: true);

        server = appBuilder.AddPostgres("openkoqis-postgres", userName: postgresUsername, password: postgresPassword);
        var database = server
            .WithLifetime(ContainerLifetime.Persistent)
            .WithDataVolume()
            .AddDatabase("openkoqis-relational", databaseName: "openkoqis");

        return resourceBuilder
            .WithReference(database)
            .WaitFor(database);
    }
}
