namespace OpenKoqis.Demo.Persistence;

internal sealed class DemoDatabaseOptions
{
    public const string SectionName = "Demo:Database";

    public bool MigrateOnStartup { get; set; }
}
