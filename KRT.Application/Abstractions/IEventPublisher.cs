using KRT.Domain.Events;

namespace KRT.Application.Abstractions;

public interface IEventPublisher
{
    Task PublishAsync(IDomainEvent domainEvent, CancellationToken ct);
}
