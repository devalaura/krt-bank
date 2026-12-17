using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KRT.Infrastructure.Persistence;

public class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages");

        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Type).HasMaxLength(50).IsRequired();
        builder.Property(m => m.Content).HasColumnType("jsonb").IsRequired();
        builder.Property(m => m.CreatedAt);
        builder.Property(m => m.ProcessedAt);
        builder.Property(m => m.AccountId);
        builder.Property(m => m.AttemptCount).HasDefaultValue(0);
        builder.Property(m => m.LastError).HasMaxLength(500);
        builder.Property(m => m.FailedAt);

        // What the worker reads: pending messages, oldest first.
        builder.HasIndex(m => m.CreatedAt)
            .HasDatabaseName("IX_OutboxMessages_Pending")
            .HasFilter("\"ProcessedAt\" IS NULL AND \"FailedAt\" IS NULL");
    }
}
