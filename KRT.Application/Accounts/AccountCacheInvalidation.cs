using KRT.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace KRT.Application.Accounts;

internal static class AccountCacheInvalidation
{
    // Runs after the change is saved, so it ignores the request's cancellation and never fails it.
    public static async Task RemoveAccountAsync(this ICacheService cache, Guid id, ILogger logger)
    {
        try
        {
            await cache.RemoveAsync(AccountCacheKey.For(id), CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Cache unavailable for account {AccountId}", id);
        }
    }
}
