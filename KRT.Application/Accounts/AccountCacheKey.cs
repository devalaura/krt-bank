namespace KRT.Application.Accounts;

internal static class AccountCacheKey
{
    public static string For(Guid id) => $"account:{id}";
}
