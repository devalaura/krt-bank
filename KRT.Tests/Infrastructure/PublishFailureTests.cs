using KRT.Infrastructure.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace KRT.Tests.Infrastructure;

public class PublishFailureTests
{
    private static OperationInterruptedException Closed(ushort code) =>
        new(new ShutdownEventArgs(ShutdownInitiator.Peer, code, "closed"));

    public static TheoryData<Exception, bool> Failures => new()
    {
        // The event itself was refused: it uses up an attempt.
        { new PublishException(1, isReturn: false), false },
        { Closed(406), false },
        { Closed(311), false },
        { new ArgumentException("bad message"), false },
        // The broker cannot be used by anyone: no attempt is used.
        { Closed(320), true },
        { Closed(403), true },
        { Closed(404), true },
        { new BrokerUnreachableException(new IOException()), true },
        { new AlreadyClosedException(new ShutdownEventArgs(ShutdownInitiator.Library, 0, "closed")), true },
        { new TimeoutException(), true },
        { new OperationCanceledException(), true },
        { new IOException(), true }
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public void IsUnavailable_TellsBrokerFailuresFromEventFailures(Exception exception, bool expected)
    {
        Assert.Equal(expected, PublishFailure.IsUnavailable(exception));
    }
}
