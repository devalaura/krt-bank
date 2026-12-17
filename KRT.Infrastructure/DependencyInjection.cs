using KRT.Application.Abstractions;
using KRT.Domain.Accounts;
using KRT.Infrastructure.Caching;
using KRT.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace KRT.Infrastructure;

public static class DependencyInjection
{
    private const int CacheTimeoutMilliseconds = 1000;

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Accounts");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'Accounts' is not configured.");
        }

        services.AddDbContext<KrtDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddSingleton(TimeProvider.System);
        AddCache(services, configuration.GetConnectionString("Cache"));

        return services;
    }

    public static void WarnIfCacheIsDisabled(this IServiceProvider services)
    {
        // Reads the configuration instead of resolving the cache, which would connect to Redis here.
        if (string.IsNullOrWhiteSpace(services.GetRequiredService<IConfiguration>().GetConnectionString("Cache")))
        {
            services.GetRequiredService<ILogger<NullCacheService>>()
                .LogWarning("Cache is not configured; every read goes to the database.");
        }
    }

    public static async Task MigrateDatabaseAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<KrtDbContext>().Database.MigrateAsync();
    }

    private static void AddCache(IServiceCollection services, string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddSingleton<ICacheService, NullCacheService>();

            return;
        }

        var options = ConfigurationOptions.Parse(connectionString);
        options.AbortOnConnectFail = false; // the Api starts without Redis and reconnects on its own
        // While disconnected, fail at once instead of queueing each command until it times out.
        options.BacklogPolicy = BacklogPolicy.FailFast;
        // The cache is optional and the database always answers, so a Redis that hangs or is out
        // of reach costs at most one second per command (the defaults are five).
        options.ConnectTimeout = CacheTimeoutMilliseconds;
        options.AsyncTimeout = CacheTimeoutMilliseconds;
        options.SyncTimeout = CacheTimeoutMilliseconds;
        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(options));
        services.AddSingleton<ICacheService, RedisCacheService>();
    }
}
