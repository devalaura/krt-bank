using System.Globalization;
using KRT.Application.Abstractions;
using KRT.Application.Accounts;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace KRT.Tests.Application;

public class AccountCacheTests
{
    [Theory]
    [InlineData("2026-12-16T13:20:00Z", "2026-12-17T03:00:00Z")]
    [InlineData("2026-12-17T02:30:00Z", "2026-12-17T03:00:00Z")]
    [InlineData("2026-12-17T03:00:00Z", "2026-12-18T03:00:00Z")]
    public void NextMidnightInBrasilia_ReturnsStartOfNextDay(string now, string expected)
    {
        var result = AccountCache.NextMidnightInBrasilia(Parse(now));

        Assert.Equal(Parse(expected), result);
    }

    [Fact]
    public void NextMidnightInBrasilia_MidnightSkippedByDaylightSaving_ReturnsOneAm()
    {
        // On 2018-11-04 clocks in Brasília jumped from 00:00 to 01:00 (UTC-2).
        var result = AccountCache.NextMidnightInBrasilia(Parse("2018-11-03T15:00:00Z"));

        Assert.Equal(Parse("2018-11-04T03:00:00Z"), result);
    }

    [Fact]
    public void NextMidnight_FixedUtcMinus3Fallback_ReturnsThreeAmUtc()
    {
        var fallback = TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "BRT", "BRT");

        var result = AccountCache.NextMidnight(Parse("2026-12-16T13:20:00Z"), fallback);

        Assert.Equal(Parse("2026-12-17T03:00:00Z"), result);
    }

    [Fact]
    public void FindBrasilia_ReturnsZoneWithUtcMinus3Today()
    {
        var zone = AccountCache.FindBrasilia();

        Assert.Equal(TimeSpan.FromHours(-3), zone.GetUtcOffset(Parse("2026-12-16T13:20:00Z")));
    }

    [Fact]
    public async Task WriteAfterChangeAsync_FirstAttemptFails_RetriesOnce()
    {
        var cache = Substitute.For<ICacheService>();
        var entry = new CachedAccount(null);
        var id = Guid.NewGuid();
        cache.SetAsync($"account:{id}", entry, Arg.Any<DateTimeOffset>(), CancellationToken.None)
            .Returns(_ => throw new InvalidOperationException(), _ => Task.CompletedTask);

        await cache.WriteAfterChangeAsync(id, entry, Parse("2026-12-16T13:20:00Z"), Substitute.For<ILogger>());

        await cache.Received(2).SetAsync(
            $"account:{id}", entry, Parse("2026-12-17T03:00:00Z"), CancellationToken.None);
    }

    [Fact]
    public async Task WriteAfterChangeAsync_AllAttemptsFail_DoesNotThrow()
    {
        var cache = Substitute.For<ICacheService>();
        cache.SetAsync(Arg.Any<string>(), Arg.Any<CachedAccount>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException());

        await cache.WriteAfterChangeAsync(
            Guid.NewGuid(), new CachedAccount(null), Parse("2026-12-16T13:20:00Z"), Substitute.For<ILogger>());

        await cache.Received(2).SetAsync(
            Arg.Any<string>(), Arg.Any<CachedAccount>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    private static DateTimeOffset Parse(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);
}
