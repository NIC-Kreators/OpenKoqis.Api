namespace OpenKoqis.Humans.Infrastructure.Persistence;

/// <summary>
/// Settings of the Humans database, bound from the <see cref="SectionName"/> section.
/// </summary>
public sealed class HumansDatabaseOptions
{
    public const string SectionName = "Humans:Database";

    /// <summary>
    /// Whether pending migrations are applied when the host starts.
    /// </summary>
    public bool MigrateOnStartup { get; init; }
}
