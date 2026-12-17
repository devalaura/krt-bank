namespace KRT.Infrastructure.Persistence;

public class OutboxMessage(Guid id, Guid accountId, string type, string content, DateTimeOffset createdAt)
{
    private const int LastErrorMaxLength = 500;

    // Each retry waits four times longer than the one before: 30 s, 2 min, 8 min… with the default.
    private const int RetryDelayGrowth = 4;

    public Guid Id { get; private set; } = id;
    public Guid AccountId { get; private set; } = accountId;
    public string Type { get; private set; } = type;
    public string Content { get; private set; } = content;
    public DateTimeOffset CreatedAt { get; private set; } = createdAt;
    public DateTimeOffset? ProcessedAt { get; set; }
    public int AttemptCount { get; private set; }
    public string? LastError { get; private set; }
    public DateTimeOffset? NextAttemptAt { get; private set; }
    public DateTimeOffset? FailedAt { get; private set; }

    // For failures caused by the event itself. The next attempt waits longer each time, so a
    // short refusal by the broker does not use up the attempts. A failed message is kept, but no
    // longer read.
    public void RecordFailure(Exception exception, DateTimeOffset now, int maxAttempts, TimeSpan retryDelay)
    {
        var error = $"{exception.GetType().Name}: {exception.Message}";

        LastError = error.Length <= LastErrorMaxLength ? error : error[..LastErrorMaxLength];
        AttemptCount++;

        if (AttemptCount >= maxAttempts)
        {
            FailedAt = now;
            NextAttemptAt = null;

            return;
        }

        NextAttemptAt = now + retryDelay * Math.Pow(RetryDelayGrowth, AttemptCount - 1);
    }
}
