namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;

/// <summary>
/// Container images the tests run against; the same versions the Aspire AppHost starts in development.
/// </summary>
internal static class ContainerImages
{
    public const string Postgres = "postgres:18.3";
    public const string Keycloak = "quay.io/keycloak/keycloak:26.6";
    public const string Garnet = "ghcr.io/microsoft/garnet:1.0";
}
