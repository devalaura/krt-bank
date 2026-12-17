using KRT.Infrastructure.Persistence;

namespace KRT.Tests.Infrastructure;

public class OutboxMessageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 13, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    private readonly OutboxMessage _message = new(Guid.NewGuid(), Guid.NewGuid(), "AccountCreated", "{}", Now);

    [Fact]
    public void RecordFailure_FailsOnlyAtTheLastAttempt()
    {
        _message.RecordFailure(new InvalidOperationException("refused"), Now, 3, RetryDelay);
        _message.RecordFailure(new InvalidOperationException("refused"), Now, 3, RetryDelay);

        Assert.Equal(2, _message.AttemptCount);
        Assert.Null(_message.FailedAt);

        _message.RecordFailure(new InvalidOperationException("refused again"), Now, 3, RetryDelay);

        Assert.Equal(3, _message.AttemptCount);
        Assert.Equal(Now, _message.FailedAt);
        Assert.Null(_message.NextAttemptAt);
        Assert.Equal("InvalidOperationException: refused again", _message.LastError);
        Assert.Null(_message.ProcessedAt);
    }

    [Fact]
    public void RecordFailure_EachRetryWaitsFourTimesLonger()
    {
        _message.RecordFailure(new InvalidOperationException("refused"), Now, 4, RetryDelay);

        Assert.Equal(Now.AddSeconds(30), _message.NextAttemptAt);

        _message.RecordFailure(new InvalidOperationException("refused"), Now, 4, RetryDelay);

        Assert.Equal(Now.AddMinutes(2), _message.NextAttemptAt);

        _message.RecordFailure(new InvalidOperationException("refused"), Now, 4, RetryDelay);

        Assert.Equal(Now.AddMinutes(8), _message.NextAttemptAt);
    }

    [Fact]
    public void RecordFailure_TruncatesLongError()
    {
        _message.RecordFailure(new InvalidOperationException(new string('x', 900)), Now, 3, RetryDelay);

        Assert.Equal(500, _message.LastError!.Length);
    }
}
