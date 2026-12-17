using KRT.Application.Abstractions;

namespace KRT.Infrastructure.Caching;

// Caches nothing, so every read goes to the database. Used when no Redis is configured.
public class NullCacheService : ICacheService
{
    public Task<T?> GetAsync<T>(string key, CancellationToken ct) => Task.FromResult<T?>(default);

    public Task SetAsync<T>(string key, T value, DateTimeOffset expiresAt, CancellationToken ct) => Task.CompletedTask;

    public Task<bool> SetIfAbsentAsync<T>(string key, T value, DateTimeOffset expiresAt, CancellationToken ct) =>
        Task.FromResult(false);

    public Task RemoveAsync(string key, CancellationToken ct) => Task.CompletedTask;
}
