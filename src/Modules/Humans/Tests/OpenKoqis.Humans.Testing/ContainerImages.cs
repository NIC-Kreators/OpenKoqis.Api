namespace OpenKoqis.Humans.Testing;

/// <summary>
/// Container images the tests run against; the same versions the Aspire AppHost starts in development.
/// </summary>
public static class ContainerImages
{
    public const string Postgres = "postgres:18.3";
    public const string Kratos = "oryd/kratos:v1.3.1";
    public const string Mailpit = "axllent/mailpit:latest";
    public const string Garnet = "ghcr.io/microsoft/garnet:1.0";
}
