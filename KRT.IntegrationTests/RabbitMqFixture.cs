using RabbitMQ.Client;
using Testcontainers.RabbitMq;

namespace KRT.IntegrationTests;

public sealed class RabbitMqFixture : IAsyncLifetime
{
    public const string Exchange = "krt.accounts";

    public RabbitMqContainer Container { get; } = new RabbitMqBuilder("rabbitmq:3-management").Build();

    public string ConnectionString => Container.GetConnectionString();

    public Task InitializeAsync() => Container.StartAsync();

    public Task DisposeAsync() => Container.DisposeAsync().AsTask();

    // A queue of one "area", bound to every account event.
    public async Task<TestQueue> BindQueueAsync()
    {
        var factory = new ConnectionFactory { Uri = new Uri(ConnectionString) };
        var connection = await factory.CreateConnectionAsync();
        var channel = await connection.CreateChannelAsync();
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true);
        var queue = await channel.QueueDeclareAsync();
        await channel.QueueBindAsync(queue.QueueName, Exchange, "account.#");

        return new TestQueue(connection, channel, queue.QueueName);
    }
}

public sealed class TestQueue(IConnection connection, IChannel channel, string name) : IAsyncDisposable
{
    // Waits up to the timeout for the next message.
    public async Task<BasicGetResult?> NextAsync(TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(2));

        while (true)
        {
            var message = await channel.BasicGetAsync(name, autoAck: true);

            if (message is not null || DateTime.UtcNow > deadline)
            {
                return message;
            }

            await Task.Delay(100);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await channel.DisposeAsync();
        await connection.DisposeAsync();
    }
}
