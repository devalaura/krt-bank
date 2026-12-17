namespace KRT.Application.Accounts;

public static class AccountCacheKey
{
    // The version changes whenever the cached format (CachedAccount, AccountResponse) changes, so
    // entries written by an older release are never read as the new format.
    public static string For(Guid id) => $"account:v1:{id}";
}
