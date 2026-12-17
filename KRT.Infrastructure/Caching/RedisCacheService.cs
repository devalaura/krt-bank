using System.Text.Json;
using KRT.Application.Abstractions;
using StackExchange.Redis;

namespace KRT.Infrastructure.Caching;

// Redis failures are not handled here: the use cases log them and go to the database.
// StackExchange.Redis takes no CancellationToken, hence WaitAsync.
public sealed class RedisCacheService(IConnectionMultiplexer redis, TimeProvider timeProvider) : ICacheService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<T?> GetAsync<T>(string key, CancellationToken ct)
    {
        var value = await redis.GetDatabase().StringGetAsync(key).WaitAsync(ct);

        if (value.IsNullOrEmpty)
        {
            return default;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(value.ToString(), Json);
        }
        catch (JsonException)
        {
            // An entry that cannot be read is removed and treated as missing; otherwise the next
            // read, which only writes to an empty key, would never replace it.
            await redis.GetDatabase().KeyDeleteAsync(key).WaitAsync(ct);

            return default;
        }
    }

    public Task SetAsync<T>(string key, T value, DateTimeOffset expiresAt, CancellationToken ct) =>
        WriteAsync(key, value, expiresAt, When.Always, ct);

    public Task<bool> SetIfAbsentAsync<T>(string key, T value, DateTimeOffset expiresAt, CancellationToken ct) =>
        WriteAsync(key, value, expiresAt, When.NotExists, ct);

    public Task RemoveAsync(string key, CancellationToken ct) =>
        redis.GetDatabase().KeyDeleteAsync(key).WaitAsync(ct);

    private async Task<bool> WriteAsync<T>(
        string key, T value, DateTimeOffset expiresAt, When when, CancellationToken ct)
    {
        var timeToLive = expiresAt - timeProvider.GetUtcNow();

        // Redis refuses an expiry under one millisecond.
        if (timeToLive < TimeSpan.FromMilliseconds(1))
        {
            return false;
        }

        var json = JsonSerializer.Serialize(value, Json);

        return await redis.GetDatabase().StringSetAsync(key, json, timeToLive, when).WaitAsync(ct);
    }
}
