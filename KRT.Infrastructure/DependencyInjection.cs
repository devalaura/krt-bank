using KRT.Application.Abstractions;
using KRT.Domain.Accounts;
using KRT.Infrastructure.Caching;
using KRT.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KRT.Infrastructure;

public static class DependencyInjection
{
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
        services.AddSingleton<ICacheService, NullCacheService>(); // replaced by Redis in stage 6

        return services;
    }

    public static async Task MigrateDatabaseAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<KrtDbContext>().Database.MigrateAsync();
    }
}
