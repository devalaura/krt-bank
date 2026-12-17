using System.Diagnostics;
using System.Text;
using KRT.Application.Abstractions;
using KRT.Infrastructure.Messaging;

namespace KRT.IntegrationTests;

public class RabbitMqEventPublisherTests(RabbitMqFixture rabbit) : IClassFixture<RabbitMqFixture>
{
    private static readonly DateTimeOffset OccurredAt = new(2026, 12, 17, 13, 0, 0, TimeSpan.Zero);

    private static EventMessage NewMessage() =>
        new(Guid.NewGuid(), "AccountCreated", "{\"type\":\"AccountCreated\"}", OccurredAt);

    [Fact]
    public async Task PublishAsync_DeliversPersistentMessageWithRoutingKey()
    {
        await using var queue = await rabbit.BindQueueAsync();
        await using var publisher = new RabbitMqEventPublisher(new Uri(rabbit.ConnectionString));
        var message = NewMessage();

        await publisher.PublishAsync(message, CancellationToken.None);

        var received = (await queue.NextAsync())!;
        Assert.Equal("account.created", received.RoutingKey);
        Assert.Equal(message.EventId.ToString(), received.BasicProperties.MessageId);
        Assert.Equal("application/json", received.BasicProperties.ContentType);
        Assert.True(received.BasicProperties.Persistent);
        // When the account changed, not when the message was sent.
        Assert.Equal(OccurredAt.ToUnixTimeSeconds(), received.BasicProperties.Timestamp.UnixTime);
        Assert.Equal(message.Content, Encoding.UTF8.GetString(received.Body.Span));
    }

    [Fact]
    public async Task PublishAsync_EveryBoundQueueGetsItsOwnCopy()
    {
        await using var fraud = await rabbit.BindQueueAsync();
        await using var cards = await rabbit.BindQueueAsync();
        await using var publisher = new RabbitMqEventPublisher(new Uri(rabbit.ConnectionString));

        await publisher.PublishAsync(NewMessage(), CancellationToken.None);

        Assert.NotNull(await fraud.NextAsync());
        Assert.NotNull(await cards.NextAsync());
    }

    [Fact]
    public async Task PublishAsync_BrokerNotListening_ThrowsUnavailable()
    {
        await using var publisher = new RabbitMqEventPublisher(new Uri("amqp://krt@localhost:1"));

        await Assert.ThrowsAsync<MessagingUnavailableException>(
            () => publisher.PublishAsync(NewMessage(), CancellationToken.None));
    }

    [Fact]
    public async Task PublishAsync_BrokerStopsAndReturns_PublishesAgain()
    {
        await using var publisher = new RabbitMqEventPublisher(new Uri(rabbit.ConnectionString));
        await publisher.PublishAsync(NewMessage(), CancellationToken.None);

        await rabbit.Container.ExecAsync(["rabbitmqctl", "stop_app"]);

        try
        {
            await Assert.ThrowsAsync<MessagingUnavailableException>(
                () => publisher.PublishAsync(NewMessage(), CancellationToken.None));
        }
        finally
        {
            await rabbit.Container.ExecAsync(["rabbitmqctl", "start_app"]);
        }

        await publisher.PublishAsync(NewMessage(), CancellationToken.None);
    }

    [Fact]
    public async Task PublishAsync_BrokerHangs_GivesUpAfterTheTimeout()
    {
        await using var publisher = new RabbitMqEventPublisher(new Uri(rabbit.ConnectionString));
        await publisher.PublishAsync(NewMessage(), CancellationToken.None);
        await rabbit.Container.PauseAsync();

        try
        {
            var elapsed = Stopwatch.StartNew();

            await Assert.ThrowsAsync<MessagingUnavailableException>(
                () => publisher.PublishAsync(NewMessage(), CancellationToken.None));

            Assert.InRange(elapsed.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
        }
        finally
        {
            await rabbit.Container.UnpauseAsync();
        }
    }
}
