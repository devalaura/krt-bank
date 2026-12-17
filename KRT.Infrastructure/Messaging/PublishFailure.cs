using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace KRT.Infrastructure.Messaging;

// Tells a failure of the broker (no attempt is used) from a refusal of one event (it is).
internal static class PublishFailure
{
    public static bool IsUnavailable(Exception exception) => exception switch
    {
        PublishException => false, // the broker refused this message (nack)
        AlreadyClosedException => true,
        // The broker closed the channel: only these two codes are about the message. The others
        // (access refused, exchange missing, connection forced) would fail every event.
        OperationInterruptedException interrupted => interrupted.ShutdownReason?.ReplyCode
            is not (Constants.PreconditionFailed or Constants.ContentTooLarge),
        BrokerUnreachableException or TimeoutException or OperationCanceledException or IOException => true,
        _ => false
    };
}
