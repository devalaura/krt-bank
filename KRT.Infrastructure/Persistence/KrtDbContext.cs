using KRT.Domain.Accounts;
using Microsoft.EntityFrameworkCore;

namespace KRT.Infrastructure.Persistence;

public class KrtDbContext(DbContextOptions<KrtDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(KrtDbContext).Assembly);
    }
}
