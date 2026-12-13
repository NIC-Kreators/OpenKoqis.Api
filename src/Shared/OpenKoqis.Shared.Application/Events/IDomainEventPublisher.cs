using OpenKoqis.Shared.Kernel.Events;

namespace OpenKoqis.Shared.Application.Events;

/// <summary>
/// Port for publishing domain and integration events to subscribing modules without coupling callers to the underlying
/// message bus implementation.
/// </summary>
public interface IDomainEventPublisher
{
    /// <summary>
    /// Publishes <paramref name="domainEvent"/> asynchronously to all registered subscribers.
    /// </summary>
    ValueTask PublishAsync<TEvent>(TEvent domainEvent, CancellationToken ct = default)
        where TEvent : IDomainEvent;
}
