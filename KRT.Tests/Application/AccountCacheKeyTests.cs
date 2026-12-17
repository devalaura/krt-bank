using KRT.Application.Accounts;

namespace KRT.Tests.Application;

public class AccountCacheKeyTests
{
    [Fact]
    public void For_IsTheKeyTheUseCasesRead()
    {
        var id = Guid.NewGuid();

        Assert.Equal($"account:v1:{id}", AccountCacheKey.For(id));
        Assert.Equal(AccountCache.Key(id), AccountCacheKey.For(id));
    }
}
