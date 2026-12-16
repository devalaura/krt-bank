using KRT.Domain.Accounts;

namespace KRT.Domain.Events;

public interface IDomainEvent
{
    Guid EventId { get; }
    Guid AccountId { get; }
    AccountStatus Status { get; }
    DateTimeOffset OccurredAt { get; }
}
