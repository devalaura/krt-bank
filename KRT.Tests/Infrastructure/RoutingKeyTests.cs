using KRT.Infrastructure.Messaging;

namespace KRT.Tests.Infrastructure;

public class RoutingKeyTests
{
    [Theory]
    [InlineData("AccountCreated", "account.created")]
    [InlineData("AccountUpdated", "account.updated")]
    [InlineData("AccountDeleted", "account.deleted")]
    public void From_EventType_ReturnsTopicKey(string type, string expected)
    {
        Assert.Equal(expected, RoutingKey.From(type));
    }
}
