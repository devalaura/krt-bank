namespace KRT.Application.Accounts;

/// <summary>What the cache holds for an account. <c>Account</c> is null when the account was deleted.</summary>
internal sealed record CachedAccount(AccountResponse? Account);
