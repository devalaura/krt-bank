using KRT.Application.Abstractions;
using KRT.Application.Exceptions;
using KRT.Domain.Accounts;
using Microsoft.Extensions.Logging;

namespace KRT.Application.Accounts;

public class GetAccount(
    IAccountRepository repository,
    ICacheService cache,
    TimeProvider timeProvider,
    ILogger<GetAccount> logger)
{
    public async Task<AccountResponse> ExecuteAsync(Guid id, CancellationToken ct)
    {
        var key = AccountCache.Key(id);
        var cached = await ReadCacheAsync(key, id, ct);

        if (cached is not null)
        {
            return cached.Account ?? throw new AccountNotFoundException(id);
        }

        var account = await repository.GetByIdAsync(id, ct) ?? throw new AccountNotFoundException(id);
        var response = AccountResponse.From(account);
        await WriteCacheAsync(key, response, ct);

        return response;
    }

    private async Task<CachedAccount?> ReadCacheAsync(string key, Guid id, CancellationToken ct)
    {
        try
        {
            return await cache.GetAsync<CachedAccount>(key, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Cache unavailable for account {AccountId}", id);

            return null;
        }
    }

    // Only fills an empty key: if an update or delete wrote the entry after this request read
    // the database, that newer entry wins.
    private async Task WriteCacheAsync(string key, AccountResponse response, CancellationToken ct)
    {
        try
        {
            var expiresAt = AccountCache.NextMidnightInBrasilia(timeProvider.GetUtcNow());
            await cache.SetIfAbsentAsync(key, new CachedAccount(response), expiresAt, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Cache unavailable for account {AccountId}", response.Id);
        }
    }
}
