using OpenKoqis.Shared.Application.Events;
using OpenKoqis.Shared.Kernel.Events;
using Wolverine;

namespace OpenKoqis.Shared.Infrastructure.Messaging;

/// <summary>
/// <see cref="IDomainEventPublisher"/> adapter backed by Wolverine's <see cref="IMessageBus"/>.
/// </summary>
internal sealed class WolverineDomainEventPublisher(IMessageBus messageBus) : IDomainEventPublisher
{
    public ValueTask PublishAsync<TEvent>(TEvent domainEvent, CancellationToken ct = default)
        where TEvent : IDomainEvent
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        ct.ThrowIfCancellationRequested();

        return messageBus.PublishAsync(domainEvent);
    }
}
