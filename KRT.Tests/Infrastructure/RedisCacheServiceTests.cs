using KRT.Application.Accounts;
using KRT.Infrastructure.Caching;
using NSubstitute;
using StackExchange.Redis;

namespace KRT.Tests.Infrastructure;

public class RedisCacheServiceTests
{
    private const string Key = "account:1";
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 13, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(2);

    private readonly IDatabase _database = Substitute.For<IDatabase>();
    private readonly RedisCacheService _cache;

    public RedisCacheServiceTests()
    {
        var redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object>()).Returns(_database);
        var timeProvider = Substitute.For<TimeProvider>();
        timeProvider.GetUtcNow().Returns(Now);
        _cache = new RedisCacheService(redis, timeProvider);
    }

    private static CachedAccount Entry => new(new AccountResponse(
        Guid.Parse("11111111-1111-1111-1111-111111111111"),
        "Maria da Silva", "***.982.247-**", "Active", Now, null));

    [Fact]
    public async Task SetAsync_WritesCamelCaseJsonWithTimeToExpiration()
    {
        await _cache.SetAsync(Key, Entry, Now + Ttl, CancellationToken.None);

        var json = WrittenJson(When.Always);
        Assert.Contains("\"holderName\":\"Maria da Silva\"", json);
        Assert.Contains("\"cpf\":\"***.982.247-**\"", json);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetIfAbsentAsync_WritesOnlyWhenKeyIsEmpty(bool stored)
    {
        _database.StringSetAsync(Key, Arg.Any<RedisValue>(), Ttl, When.NotExists).Returns(stored);

        var result = await _cache.SetIfAbsentAsync(Key, Entry, Now + Ttl, CancellationToken.None);

        Assert.Equal(stored, result);
        WrittenJson(When.NotExists);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-60)]
    public async Task Set_AlreadyExpired_DoesNotCallRedis(int seconds)
    {
        var expiresAt = Now.AddSeconds(seconds);

        await _cache.SetAsync(Key, Entry, expiresAt, CancellationToken.None);
        var stored = await _cache.SetIfAbsentAsync(Key, Entry, expiresAt, CancellationToken.None);

        Assert.False(stored);
        Assert.Empty(_database.ReceivedCalls());
    }

    [Fact]
    public async Task GetAsync_StoredEntry_IsDeserialized()
    {
        await _cache.SetAsync(Key, Entry, Now + Ttl, CancellationToken.None);
        _database.StringGetAsync(Key).Returns(WrittenJson(When.Always));

        Assert.Equal(Entry, await _cache.GetAsync<CachedAccount>(Key, CancellationToken.None));
    }

    [Fact]
    public async Task GetAsync_DeletedMarker_HasNoAccount()
    {
        _database.StringGetAsync(Key).Returns("{\"account\":null}");

        var entry = await _cache.GetAsync<CachedAccount>(Key, CancellationToken.None);

        Assert.NotNull(entry);
        Assert.Null(entry.Account);
    }

    [Fact]
    public async Task GetAsync_MissingKey_ReturnsDefault()
    {
        _database.StringGetAsync(Key).Returns(RedisValue.Null);

        Assert.Null(await _cache.GetAsync<CachedAccount>(Key, CancellationToken.None));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"account\":\"text\"}")]
    public async Task GetAsync_UnreadableEntry_DeletesKeyAndReturnsDefault(string stored)
    {
        _database.StringGetAsync(Key).Returns(stored);

        Assert.Null(await _cache.GetAsync<CachedAccount>(Key, CancellationToken.None));
        await _database.Received(1).KeyDeleteAsync(Key);
    }

    [Fact]
    public async Task RemoveAsync_DeletesKey()
    {
        await _cache.RemoveAsync(Key, CancellationToken.None);

        await _database.Received(1).KeyDeleteAsync(Key);
    }

    [Fact]
    public async Task GetAsync_CanceledRequest_StopsWaiting()
    {
        _database.StringGetAsync(Key).Returns(new TaskCompletionSource<RedisValue>().Task);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _cache.GetAsync<CachedAccount>(Key, new CancellationToken(canceled: true)));
    }

    private string WrittenJson(When when)
    {
        var call = Assert.Single(_database.ReceivedCalls(), c => c.GetMethodInfo().Name == "StringSetAsync");
        var arguments = call.GetArguments();
        Assert.Equal((RedisKey)Key, arguments[0]);
        Assert.Equal(Ttl, arguments[2]);
        Assert.Equal(when, arguments[3]);

        return ((RedisValue)arguments[1]!).ToString();
    }
}
