using KRT.Domain.Accounts;

namespace KRT.Domain.Events;

public sealed record AccountUpdated(Guid AccountId, AccountStatus Status, DateTimeOffset OccurredAt) : IDomainEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
}
