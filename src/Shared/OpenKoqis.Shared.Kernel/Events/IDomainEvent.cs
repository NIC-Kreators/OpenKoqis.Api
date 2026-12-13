namespace OpenKoqis.Shared.Kernel.Events;

/// <summary>
/// Marker interface for domain and integration events raised by modules.
/// Kept framework-free in the shared kernel so domain and application layers never depend on a messaging library.
/// </summary>
public interface IDomainEvent
{
    /// <summary>
    /// UTC timestamp of when the event occurred.
    /// </summary>
    DateTime OccurredAt { get; }
}
