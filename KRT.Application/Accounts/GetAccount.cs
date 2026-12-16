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
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public async Task<AccountResponse> ExecuteAsync(Guid id, CancellationToken ct)
    {
        var key = AccountCacheKey.For(id);
        var cached = await ReadCacheAsync(key, id, ct);

        if (cached is not null)
        {
            return cached;
        }

        var account = await repository.GetByIdAsync(id, ct) ?? throw new AccountNotFoundException(id);
        var response = AccountResponse.From(account);
        await WriteCacheAsync(key, response, ct);

        return response;
    }

    internal static DateTimeOffset NextMidnightInBrasilia(DateTimeOffset now)
    {
        var midnight = TimeZoneInfo.ConvertTime(now, Brasilia).Date.AddDays(1);

        // Daylight saving time in Brazil used to start at midnight, which then did not exist.
        if (Brasilia.IsInvalidTime(midnight))
        {
            midnight = midnight.AddHours(1);
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(midnight, Brasilia), TimeSpan.Zero);
    }

    private async Task<AccountResponse?> ReadCacheAsync(string key, Guid id, CancellationToken ct)
    {
        try
        {
            return await cache.GetAsync<AccountResponse>(key, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Cache unavailable for account {AccountId}", id);

            return null;
        }
    }

    private async Task WriteCacheAsync(string key, AccountResponse response, CancellationToken ct)
    {
        try
        {
            var expiresAt = NextMidnightInBrasilia(timeProvider.GetUtcNow());
            await cache.SetAsync(key, response, expiresAt, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Cache unavailable for account {AccountId}", response.Id);
        }
    }
}
