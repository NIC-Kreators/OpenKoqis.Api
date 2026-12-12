namespace OpenKoqis.AppHost.Resources;

public static class Kratos
{
    private const string KratosImage = "oryd/kratos";
    private const string KratosTag = "v1.3.1";
    private const string MailpitImage = "axllent/mailpit";
    private const string MailpitTag = "latest";

    /// <summary>
    /// Injects Ory Kratos (headless identity server) and Mailpit (local SMTP capture) for development.
    /// Kratos shares the Postgres server using its own <c>kratos</c> database and runs SQL migrations before start.
    /// </summary>
    public static IResourceBuilder<TDestination> WithKratos<TDestination>(
        this IResourceBuilder<TDestination> resourceBuilder,
        IDistributedApplicationBuilder appBuilder,
        IResourceBuilder<PostgresServerResource> postgres)
        where TDestination : IResourceWithEnvironment, IResourceWithWaitSupport
    {
        var kratosDb = postgres.AddDatabase("openkoqis-kratos-db", databaseName: "kratos");

        var mailpit = appBuilder
            .AddContainer("openkoqis-mailpit", MailpitImage, MailpitTag)
            .WithEndpoint(port: 1025, targetPort: 1025, name: "smtp")
            .WithHttpEndpoint(port: 8025, targetPort: 8025, name: "http");

        var kratosDsn = ReferenceExpression.Create(
            $"postgres://{postgres.Resource.UserNameReference}:{postgres.Resource.PasswordParameter}@{postgres.Resource.PrimaryEndpoint.Property(EndpointProperty.Host)}:{postgres.Resource.PrimaryEndpoint.Property(EndpointProperty.Port)}/kratos?sslmode=disable");

        var smtpUri = ReferenceExpression.Create(
            $"smtp://{mailpit.GetEndpoint("smtp").Property(EndpointProperty.Host)}:{mailpit.GetEndpoint("smtp").Property(EndpointProperty.Port)}/?disable_starttls=true");

        var migrate = appBuilder
            .AddContainer("openkoqis-kratos-migrate", KratosImage, KratosTag)
            .WithBindMount("./config/kratos", "/etc/config/kratos", isReadOnly: true)
            .WithEnvironment("DSN", kratosDsn)
            .WithArgs("-c", "/etc/config/kratos/kratos.yml", "migrate", "sql", "-e", "--yes")
            .WaitFor(kratosDb);

        var telegramClientId = appBuilder.AddParameter("telegram-oidc-client-id");
        var telegramClientSecret = appBuilder.AddParameter("telegram-oidc-client-secret", secret: true);

        var kratos = appBuilder
            .AddContainer("openkoqis-kratos", KratosImage, KratosTag)
            .WithBindMount("./config/kratos", "/etc/config/kratos", isReadOnly: true)
            .WithHttpEndpoint(targetPort: 4433, name: "public")
            .WithHttpEndpoint(targetPort: 4434, name: "admin")
            .WithHttpHealthCheck("/health/ready", endpointName: "public")
            .WithEnvironment("DSN", kratosDsn)
            .WithEnvironment("COURIER_SMTP_CONNECTION_URI", smtpUri)
            .WithEnvironment("SELFSERVICE_METHODS_OIDC_CONFIG_PROVIDERS_0_CLIENT_ID", telegramClientId)
            .WithEnvironment("SELFSERVICE_METHODS_OIDC_CONFIG_PROVIDERS_0_CLIENT_SECRET", telegramClientSecret)
            .WithArgs("serve", "-c", "/etc/config/kratos/kratos.yml", "--dev", "--watch-courier")
            .WaitForCompletion(migrate)
            .WaitFor(mailpit);

        return resourceBuilder
            .WaitFor(kratos)
            .WithEnvironment("Humans__Kratos__PublicUrl", kratos.GetEndpoint("public"))
            .WithEnvironment("Humans__Kratos__AdminUrl", kratos.GetEndpoint("admin"));
    }
}
