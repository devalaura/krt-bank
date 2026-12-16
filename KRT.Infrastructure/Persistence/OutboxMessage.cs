namespace KRT.Infrastructure.Persistence;

public class OutboxMessage(Guid id, string type, string content, DateTimeOffset createdAt)
{
    public Guid Id { get; private set; } = id;
    public string Type { get; private set; } = type;
    public string Content { get; private set; } = content;
    public DateTimeOffset CreatedAt { get; private set; } = createdAt;
    public DateTimeOffset? ProcessedAt { get; set; }
}
