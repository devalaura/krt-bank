namespace KRT.Application.Abstractions;

public interface ICacheService
{
    Task<T?> GetAsync<T>(string key, CancellationToken ct);

    Task SetAsync<T>(string key, T value, DateTimeOffset expiresAt, CancellationToken ct);

    Task RemoveAsync(string key, CancellationToken ct);
}
