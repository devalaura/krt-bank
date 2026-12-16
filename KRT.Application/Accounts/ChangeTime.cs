using KRT.Domain.Accounts;

namespace KRT.Application.Accounts;

internal static class ChangeTime
{
    // Instances' clocks can differ by a few milliseconds. If this one is behind the instance that
    // made the last change, use that change's time instead of refusing a valid request.
    public static DateTimeOffset For(Account account, TimeProvider timeProvider)
    {
        var now = timeProvider.GetUtcNow();
        var lastChange = account.UpdatedAt ?? account.CreatedAt;

        return now < lastChange ? lastChange : now;
    }
}
