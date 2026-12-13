using System.Collections.Concurrent;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenKoqis.Shared.Application.Events;
using OpenKoqis.Shared.Infrastructure.Messaging;
using OpenKoqis.Shared.Kernel.Events;

namespace OpenKoqis.Shared.Infrastructure.IntegrationTests.Messaging;

public class WolverineDomainEventPublisherTests
{
    public sealed record TestDomainEvent(Guid CorrelationId, string Payload, DateTime OccurredAt) : IDomainEvent;

    public sealed class RecordingSink
    {
        public ConcurrentQueue<TestDomainEvent> FirstHandlerEvents { get; } = new();
        public ConcurrentQueue<TestDomainEvent> SecondHandlerEvents { get; } = new();
        public TaskCompletionSource<TestDomainEvent> FirstReceived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<TestDomainEvent> SecondReceived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool FailFirstHandler { get; set; }
    }

    public sealed class FirstTestEventHandler(RecordingSink sink)
    {
        public void Handle(TestDomainEvent @event)
        {
            if (sink.FailFirstHandler)
            {
                throw new InvalidOperationException("Simulated first handler failure.");
            }

            sink.FirstHandlerEvents.Enqueue(@event);
            sink.FirstReceived.TrySetResult(@event);
        }
    }

    public sealed class SecondTestEventHandler(RecordingSink sink)
    {
        public void Handle(TestDomainEvent @event)
        {
            sink.SecondHandlerEvents.Enqueue(@event);
            sink.SecondReceived.TrySetResult(@event);
        }
    }

    private static async Task<(IHost Host, RecordingSink Sink)> StartHostAsync(bool failFirstHandler = false)
    {
        var sink = new RecordingSink { FailFirstHandler = failFirstHandler };

        var host = Host.CreateDefaultBuilder()
            .ConfigureServices((_, services) => services.AddSingleton(sink))
            .UseSharedMessaging(opts =>
            {
                opts.Discovery.DisableConventionalDiscovery()
                    .IncludeType<FirstTestEventHandler>()
                    .IncludeType<SecondTestEventHandler>();
            })
            .Build();

        await host.StartAsync();
        return (host, sink);
    }

    /// <summary>
    /// Publishing an <see cref="IDomainEvent"/> through <see cref="IDomainEventPublisher"/> delivers it
    /// to every independent handler subscribed to that event type.
    /// </summary>
    [Test]
    public async Task PublishAsync_DeliversEventToMultipleIndependentHandlers()
    {
        // Arrange
        var (host, sink) = await StartHostAsync();
        try
        {
            var expected = new TestDomainEvent(Guid.CreateVersion7(), "hello-wolverine", DateTime.UtcNow);

            // Act
            using (var scope = host.Services.CreateScope())
            {
                var publisher = scope.ServiceProvider.GetRequiredService<IDomainEventPublisher>();
                await publisher.PublishAsync(expected);
            }

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var first = await sink.FirstReceived.Task.WaitAsync(cts.Token);
            var second = await sink.SecondReceived.Task.WaitAsync(cts.Token);

            // Assert
            first.Should().Be(expected);
            second.Should().Be(expected);
        }
        finally
        {
            await host.StopAsync();
            host.Dispose();
        }
    }

    /// <summary>
    /// Because Wolverine 7 runs every handler class in its own separated local queue, a failure in one module's
    /// handler does not block another module's handler from receiving the same event.
    /// </summary>
    [Test]
    public async Task PublishAsync_WhenOneHandlerFails_OtherHandlerStillReceivesEvent()
    {
        // Arrange
        var (host, sink) = await StartHostAsync(failFirstHandler: true);
        try
        {
            var expected = new TestDomainEvent(Guid.CreateVersion7(), "isolated-delivery", DateTime.UtcNow);

            // Act
            using (var scope = host.Services.CreateScope())
            {
                var publisher = scope.ServiceProvider.GetRequiredService<IDomainEventPublisher>();
                await publisher.PublishAsync(expected);
            }

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var second = await sink.SecondReceived.Task.WaitAsync(cts.Token);

            // Assert
            second.Should().Be(expected);
            sink.FirstHandlerEvents.Should().BeEmpty();
        }
        finally
        {
            await host.StopAsync();
            host.Dispose();
        }
    }

    /// <summary>
    /// Publishing with an already-cancelled token throws <see cref="OperationCanceledException"/> without dispatching.
    /// </summary>
    [Test]
    public async Task PublishAsync_WhenCancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        var (host, _) = await StartHostAsync();
        try
        {
            using var scope = host.Services.CreateScope();
            var publisher = scope.ServiceProvider.GetRequiredService<IDomainEventPublisher>();
            using var cts = new CancellationTokenSource();
            await cts.CancelAsync();

            var @event = new TestDomainEvent(Guid.CreateVersion7(), "cancelled", DateTime.UtcNow);

            // Act
            var act = async () => await publisher.PublishAsync(@event, cts.Token);

            // Assert
            await act.Should().ThrowAsync<OperationCanceledException>();
        }
        finally
        {
            await host.StopAsync();
            host.Dispose();
        }
    }
}
