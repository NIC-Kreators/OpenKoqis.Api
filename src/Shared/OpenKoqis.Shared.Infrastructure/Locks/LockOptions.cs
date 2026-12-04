namespace OpenKoqis.Shared.Infrastructure.Locks;

/// <summary>
/// Configuration of distributed locks, bound from the <see cref="SectionName"/> section.
/// </summary>
public sealed record LockOptions
{
    public const string SectionName = "Locks";

    /// <summary>
    /// Lifetime of a lock acquired without an explicit ttl.
    /// </summary>
    public TimeSpan DefaultTtl { get; init; } = TimeSpan.FromSeconds(30);
}
