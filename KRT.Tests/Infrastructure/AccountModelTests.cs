using KRT.Domain.Accounts;
using KRT.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace KRT.Tests.Infrastructure;

public class AccountModelTests : IDisposable
{
    // Building the model never opens a connection.
    private readonly KrtDbContext _context =
        new(new DbContextOptionsBuilder<KrtDbContext>().UseNpgsql("Host=unused").Options);

    private IEntityType Account => Model.FindEntityType(typeof(Account))!;

    private IModel Model => _context.GetService<IDesignTimeModel>().Model;

    [Theory]
    [InlineData("Id", "uuid", false)]
    [InlineData("HolderName", "character varying(200)", false)]
    [InlineData("Cpf", "character varying(11)", false)]
    [InlineData("Status", "character varying(8)", false)]
    [InlineData("CreatedAt", "timestamp with time zone", false)]
    [InlineData("UpdatedAt", "timestamp with time zone", true)]
    [InlineData("DeletedAt", "timestamp with time zone", true)]
    public void Accounts_HasColumn(string name, string type, bool nullable)
    {
        var property = Account.FindProperty(name)!;

        Assert.Equal("Accounts", Account.GetTableName());
        Assert.Equal(name, property.GetColumnName());
        Assert.Equal(type, property.GetColumnType());
        Assert.Equal(nullable, property.IsNullable);
    }

    [Fact]
    public void Accounts_StoresStatusAsText()
    {
        var converter = Account.FindProperty("Status")!.GetTypeMapping().Converter!;

        Assert.Equal("Inactive", converter.ConvertToProvider(AccountStatus.Inactive));
    }

    [Fact]
    public void Accounts_UsesIdAsKey()
    {
        Assert.Equal("Id", Assert.Single(Account.FindPrimaryKey()!.Properties).Name);
    }

    [Fact]
    public void Accounts_HasUniqueCpfIndexOnlyForNotDeleted()
    {
        var index = Assert.Single(Account.GetIndexes());

        Assert.Equal("IX_Accounts_Cpf", index.GetDatabaseName());
        Assert.True(index.IsUnique);
        Assert.Equal("\"DeletedAt\" IS NULL", index.GetFilter());
    }

    [Fact]
    public void Accounts_HidesDeletedAndIgnoresDomainEvents()
    {
        Assert.NotNull(Account.GetQueryFilter());
        Assert.Null(Account.FindProperty("DomainEvents"));
        Assert.Null(Account.FindNavigation("DomainEvents"));
        Assert.Null(Account.FindProperty("IsDeleted"));
    }

    [Fact]
    public void OutboxMessages_StoresContentAsJsonb()
    {
        var outbox = Model.FindEntityType(typeof(OutboxMessage))!;

        Assert.Equal("OutboxMessages", outbox.GetTableName());
        Assert.Equal("jsonb", outbox.FindProperty("Content")!.GetColumnType());
        var indexes = outbox.GetIndexes().ToDictionary(i => i.GetDatabaseName()!);
        var pending = indexes["IX_OutboxMessages_Pending"];
        Assert.Equal("CreatedAt", Assert.Single(pending.Properties).Name);
        Assert.Equal("\"ProcessedAt\" IS NULL AND \"FailedAt\" IS NULL", pending.GetFilter());
        var byAccount = indexes["IX_OutboxMessages_Unpublished_Account"];
        Assert.Equal(["AccountId", "CreatedAt"], byAccount.Properties.Select(p => p.Name));
        Assert.Equal("\"ProcessedAt\" IS NULL", byAccount.GetFilter());
        Assert.Equal(2, indexes.Count);
        Assert.Equal("uuid", outbox.FindProperty("AccountId")!.GetColumnType());
        Assert.Equal("character varying(500)", outbox.FindProperty("LastError")!.GetColumnType());
    }

    [Fact]
    public void Accounts_HolderNameLengthMatchesFullName()
    {
        Assert.Equal(FullName.MaxLength, Account.FindProperty("HolderName")!.GetMaxLength());
    }

    [Fact]
    public void Accounts_UsesXminAsConcurrencyToken()
    {
        var version = Account.FindProperty("Version")!;

        Assert.Equal("xmin", version.GetColumnName());
        Assert.Equal("xid", version.GetColumnType());
        Assert.True(version.IsConcurrencyToken);
    }

    [Theory]
    [InlineData(typeof(Account), "CreatedAt")]
    [InlineData(typeof(Account), "UpdatedAt")]
    [InlineData(typeof(Account), "DeletedAt")]
    [InlineData(typeof(OutboxMessage), "CreatedAt")]
    [InlineData(typeof(OutboxMessage), "ProcessedAt")]
    public void Dates_AreConvertedToUtcBeforeSaving(Type entity, string name)
    {
        var converter = Model.FindEntityType(entity)!.FindProperty(name)!.GetTypeMapping().Converter!;
        var brasilia = new DateTimeOffset(2026, 12, 16, 10, 20, 0, TimeSpan.FromHours(-3));

        var stored = (DateTimeOffset)converter.ConvertToProvider(brasilia)!;

        Assert.Equal(TimeSpan.Zero, stored.Offset);
        Assert.Equal(brasilia, stored);
    }

    public void Dispose() => _context.Dispose();
}
