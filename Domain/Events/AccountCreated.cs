using Domain.Accounts;

namespace Domain.Events;

public sealed record AccountCreated(Guid AccountId, AccountStatus Status, DateTimeOffset OccurredAt) : IDomainEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
}
