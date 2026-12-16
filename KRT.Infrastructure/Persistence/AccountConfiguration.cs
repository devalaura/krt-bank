using KRT.Domain.Accounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KRT.Infrastructure.Persistence;

public class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public const string CpfIndexName = "IX_Accounts_Cpf";
    public const string VersionProperty = "Version";

    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("Accounts");

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();

        builder.Property(a => a.HolderName)
            .HasConversion(name => name.Value, value => FullName.Create(value))
            .HasMaxLength(FullName.MaxLength)
            .IsRequired();

        builder.Property(a => a.Cpf)
            .HasConversion(cpf => cpf.Value, value => Cpf.Create(value))
            .HasMaxLength(11)
            .IsRequired();

        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(8);
        builder.Property(a => a.CreatedAt);
        builder.Property(a => a.UpdatedAt);
        builder.Property(a => a.DeletedAt);

        // Optimistic concurrency on PostgreSQL's xmin system column (no column is created):
        // a change saved by another request after this one read the row makes SaveChanges fail
        // instead of overwriting it, e.g. a PATCH turning a just-deleted account Active again.
        builder.Property<uint>(VersionProperty).IsRowVersion();

        builder.Ignore(a => a.DomainEvents);
        builder.Ignore(a => a.IsDeleted);

        builder.HasQueryFilter(a => a.DeletedAt == null);

        builder.HasIndex(a => a.Cpf)
            .IsUnique()
            .HasDatabaseName(CpfIndexName)
            .HasFilter("\"DeletedAt\" IS NULL");
    }
}
