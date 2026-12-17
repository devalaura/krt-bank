namespace KRT.Infrastructure.Messaging;

public sealed class OutboxOptions
{
    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromSeconds(5);
    public int BatchSize { get; set; } = 50;
    public int MaxAttempts { get; set; } = 3;

    // Wait before the first retry of a refused event; each later retry waits four times longer.
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(30);
}
