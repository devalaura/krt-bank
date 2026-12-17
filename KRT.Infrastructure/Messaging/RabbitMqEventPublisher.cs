using System.Text;
using KRT.Application.Abstractions;
using RabbitMQ.Client;

namespace KRT.Infrastructure.Messaging;

// Connects on the first publication, so the Api starts without RabbitMQ.
public sealed class RabbitMqEventPublisher(Uri uri) : IEventPublisher, IAsyncDisposable, IDisposable
{
    private const string Exchange = "krt.accounts";

    // Covers connecting and waiting for the confirmation. ContinuationTimeout alone does not
    // limit the latter, and the outbox rows stay locked meanwhile.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly ConnectionFactory _factory = new()
    {
        Uri = uri,
        AutomaticRecoveryEnabled = true,
        ClientProvidedName = "krt-api",
        ContinuationTimeout = Timeout,
        RequestedConnectionTimeout = Timeout
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    public async Task PublishAsync(EventMessage message, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(Timeout);
        await _gate.WaitAsync(ct);

        try
        {
            IChannel channel;

            try
            {
                channel = await OpenChannelAsync(deadline.Token);
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                // No channel, no publication: whatever the reason, the event is not to blame.
                await CloseAsync();
                throw new MessagingUnavailableException(exception);
            }

            try
            {
                var properties = new BasicProperties
                {
                    Persistent = true,
                    MessageId = message.EventId.ToString(),
                    Type = message.Type,
                    ContentType = "application/json",
                    // When the account changed, not when this attempt is made.
                    Timestamp = new AmqpTimestamp(message.OccurredAt.ToUnixTimeSeconds())
                };

                await channel.BasicPublishAsync(
                    Exchange, RoutingKey.From(message.Type), mandatory: false, properties,
                    Encoding.UTF8.GetBytes(message.Content), deadline.Token);
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                // The channel may be unusable after any failure; the next call opens another.
                await CloseAsync();

                if (PublishFailure.IsUnavailable(exception))
                {
                    throw new MessagingUnavailableException(exception);
                }

                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync() => await CloseAsync();

    public void Dispose() => CloseAsync().GetAwaiter().GetResult();

    private async Task<IChannel> OpenChannelAsync(CancellationToken ct)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }

        await CloseAsync();
        _connection = await _factory.CreateConnectionAsync(ct);
        _channel = await _connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
            ct);
        await _channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);

        return _channel;
    }

    // Aborts instead of closing: a hung broker would never answer a close.
    private async Task CloseAsync()
    {
        var connection = _connection;
        var channel = _channel;
        _connection = null;
        _channel = null;

        try
        {
            if (connection is not null)
            {
                await connection.AbortAsync(TimeSpan.FromSeconds(1));
                await connection.DisposeAsync();
            }

            if (channel is not null)
            {
                await channel.DisposeAsync();
            }
        }
        catch (Exception)
        {
            // Nothing to do with a connection that is being thrown away.
        }
    }
}
