namespace KRT.Infrastructure.Messaging;

public sealed class OutboxOptions
{
    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromSeconds(5);
    public int BatchSize { get; set; } = 50;
    public int MaxAttempts { get; set; } = 3;
}
