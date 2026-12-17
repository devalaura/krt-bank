namespace KRT.Application.Abstractions;

public interface IEventPublisher
{
    /// <summary>Returns only after the broker confirms it has the message.</summary>
    Task PublishAsync(EventMessage message, CancellationToken ct);
}
