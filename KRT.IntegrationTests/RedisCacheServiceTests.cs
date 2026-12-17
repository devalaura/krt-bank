using KRT.Infrastructure.Caching;

namespace KRT.IntegrationTests;

public class RedisCacheServiceTests(RedisFixture redis) : IClassFixture<RedisFixture>
{
    private sealed record Entry(string Name);

    private readonly RedisCacheService _cache = new(redis.Connection, TimeProvider.System);
    private readonly string _key = $"test:{Guid.NewGuid()}";

    private static DateTimeOffset InOneHour => DateTimeOffset.UtcNow.AddHours(1);

    [Fact]
    public async Task SetAsync_ThenGetAsync_RoundTripsWithTimeToLive()
    {
        await _cache.SetAsync(_key, new Entry("first"), InOneHour, CancellationToken.None);

        Assert.Equal(new Entry("first"), await _cache.GetAsync<Entry>(_key, CancellationToken.None));
        var ttl = await redis.Connection.GetDatabase().KeyTimeToLiveAsync(_key);
        Assert.InRange(ttl!.Value, TimeSpan.FromMinutes(59), TimeSpan.FromHours(1));
    }

    [Fact]
    public async Task SetIfAbsentAsync_DoesNotOverwrite()
    {
        Assert.True(await _cache.SetIfAbsentAsync(_key, new Entry("first"), InOneHour, CancellationToken.None));
        Assert.False(await _cache.SetIfAbsentAsync(_key, new Entry("second"), InOneHour, CancellationToken.None));
        Assert.Equal(new Entry("first"), await _cache.GetAsync<Entry>(_key, CancellationToken.None));
    }

    [Fact]
    public async Task RemoveAsync_DeletesKey()
    {
        await _cache.SetAsync(_key, new Entry("first"), InOneHour, CancellationToken.None);

        await _cache.RemoveAsync(_key, CancellationToken.None);

        Assert.Null(await _cache.GetAsync<Entry>(_key, CancellationToken.None));
    }
}
