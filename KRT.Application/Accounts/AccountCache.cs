using KRT.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace KRT.Application.Accounts;

internal static class AccountCache
{
    private const int WriteAttempts = 2;

    // Long enough for the Redis client to reconnect after a short drop: while it is disconnected,
    // commands fail at once, so a retry right away would fail too.
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

    // Resolved on first use, so a host without time zone data does not break the type.
    private static readonly Lazy<TimeZoneInfo> Brasilia = new(FindBrasilia);

    // The version changes whenever the cached format (CachedAccount, AccountResponse) changes, so
    // entries written by an older release are never read as the new format.
    public static string Key(Guid id) => $"account:v1:{id}";

    public static DateTimeOffset NextMidnightInBrasilia(DateTimeOffset now) => NextMidnight(now, Brasilia.Value);

    internal static DateTimeOffset NextMidnight(DateTimeOffset now, TimeZoneInfo zone)
    {
        var midnight = TimeZoneInfo.ConvertTime(now, zone).Date.AddDays(1);

        // Daylight saving time in Brazil used to start at midnight, which then did not exist.
        if (zone.IsInvalidTime(midnight))
        {
            midnight = midnight.AddHours(1);
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(midnight, zone), TimeSpan.Zero);
    }

    // Brazil has had no daylight saving time since 2019, so a fixed UTC-3 is right when the
    // host has no time zone data (for example an Alpine image without tzdata).
    internal static TimeZoneInfo FindBrasilia()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.CreateCustomTimeZone("America/Sao_Paulo", TimeSpan.FromHours(-3), "Brasília", "Brasília");
        }
    }

    // Overwrites the entry after a change is saved: the new response after an update, or a
    // deleted marker after a delete. Overwriting (instead of removing) keeps a slower GET, which
    // only writes when the key is empty, from putting the old account back.
    // Runs after the save, so it ignores the request's cancellation and never fails it.
    public static async Task WriteAfterChangeAsync(
        this ICacheService cache, Guid id, CachedAccount entry, DateTimeOffset now, TimeProvider timeProvider,
        ILogger logger)
    {
        var expiresAt = NextMidnightInBrasilia(now);

        for (var attempt = 1; attempt <= WriteAttempts; attempt++)
        {
            try
            {
                await cache.SetAsync(Key(id), entry, expiresAt, CancellationToken.None);

                return;
            }
            catch (Exception ex) when (attempt < WriteAttempts)
            {
                logger.LogWarning(ex, "Cache unavailable for account {AccountId}, retrying", id);
                await Task.Delay(RetryDelay, timeProvider);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Cache not updated for account {AccountId}; it may be stale until midnight", id);
            }
        }
    }
}
