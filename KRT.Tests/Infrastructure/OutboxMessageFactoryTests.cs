using System.Text.Json;
using KRT.Domain.Accounts;
using KRT.Domain.Events;
using KRT.Infrastructure.Persistence;

namespace KRT.Tests.Infrastructure;

public class OutboxMessageFactoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 13, 20, 0, TimeSpan.Zero);

    [Fact]
    public void From_DomainEvent_CopiesIdentityTypeAndDate()
    {
        var domainEvent = new AccountUpdated(Guid.NewGuid(), AccountStatus.Inactive, Now);

        var message = OutboxMessageFactory.From(domainEvent);

        Assert.Equal(domainEvent.EventId, message.Id);
        Assert.Equal(domainEvent.AccountId, message.AccountId);
        Assert.Equal("AccountUpdated", message.Type);
        Assert.Equal(Now, message.CreatedAt);
        Assert.Null(message.ProcessedAt);
    }

    [Fact]
    public void From_DomainEvent_WritesOnlyTheAgreedFields()
    {
        var domainEvent = new AccountCreated(Guid.NewGuid(), AccountStatus.Active, Now);

        using var content = JsonDocument.Parse(OutboxMessageFactory.From(domainEvent).Content);
        var fields = content.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString());

        Assert.Equal(["accountId", "eventId", "occurredAt", "status", "type"], fields.Keys.Order());
        Assert.Equal(domainEvent.EventId.ToString(), fields["eventId"]);
        Assert.Equal(domainEvent.AccountId.ToString(), fields["accountId"]);
        Assert.Equal("AccountCreated", fields["type"]);
        Assert.Equal("Active", fields["status"]);
        Assert.Equal("2026-12-16T13:20:00Z", fields["occurredAt"]);
    }
}
