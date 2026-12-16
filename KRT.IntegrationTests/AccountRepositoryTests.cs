using KRT.Application.Exceptions;
using KRT.Domain.Accounts;
using KRT.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace KRT.IntegrationTests;

// The tests share one database, so each one uses its own CPF.
public class AccountRepositoryTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 13, 20, 0, TimeSpan.Zero);

    [Fact]
    public async Task AddAsync_SavesAccountAndOutboxMessage()
    {
        var account = NewAccount("529.982.247-25");

        await AddAsync(account);

        Assert.Empty(account.DomainEvents);
        await using var context = fixture.CreateContext();
        var stored = await new AccountRepository(context).GetByIdAsync(account.Id, CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal(account.HolderName, stored.HolderName);
        Assert.Equal(account.Cpf, stored.Cpf);
        Assert.Equal(AccountStatus.Active, stored.Status);
        Assert.Equal(Now, stored.CreatedAt);
        Assert.Empty(stored.DomainEvents);
        var message = Assert.Single(await MessagesOfAsync(account.Id));
        Assert.Equal("AccountCreated", message.Type);
        Assert.Null(message.ProcessedAt);
    }

    [Fact]
    public async Task UpdateAsync_TrackedAccount_SavesChangeAndOutboxMessage()
    {
        var account = NewAccount("111.444.777-35");
        await AddAsync(account);

        await using (var context = fixture.CreateContext())
        {
            var repository = new AccountRepository(context);
            var stored = (await repository.GetByIdAsync(account.Id, CancellationToken.None))!;
            stored.Update(FullName.Create("Maria Souza"), AccountStatus.Inactive, Now.AddHours(1));
            await repository.UpdateAsync(stored, CancellationToken.None);
            Assert.Empty(stored.DomainEvents);
        }

        await AssertUpdatedAsync(account.Id);
    }

    [Fact]
    public async Task UpdateAsync_UntrackedAccount_SavesChangeAndOutboxMessage()
    {
        var account = NewAccount("123.456.789-09");
        await AddAsync(account);
        account.Update(FullName.Create("Maria Souza"), AccountStatus.Inactive, Now.AddHours(1));

        await using (var context = fixture.CreateContext())
        {
            await new AccountRepository(context).UpdateAsync(account, CancellationToken.None);
        }

        await AssertUpdatedAsync(account.Id);
    }

    [Fact]
    public async Task UpdateAsync_DeletedAccount_KeepsRowHidesItAndFreesCpf()
    {
        var account = NewAccount("987.654.321-00");
        await AddAsync(account);
        account.Delete(Now.AddHours(1));

        await using (var context = fixture.CreateContext())
        {
            await new AccountRepository(context).UpdateAsync(account, CancellationToken.None);
        }

        await using (var context = fixture.CreateContext())
        {
            var repository = new AccountRepository(context);
            Assert.Null(await repository.GetByIdAsync(account.Id, CancellationToken.None));
            Assert.False(await repository.ExistsByCpfAsync(account.Cpf, CancellationToken.None));
            var row = await context.Accounts.IgnoreQueryFilters().SingleAsync(a => a.Id == account.Id);
            Assert.Equal(Now.AddHours(1), row.DeletedAt);
            Assert.Equal(AccountStatus.Inactive, row.Status);
        }

        await AddAsync(NewAccount("987.654.321-00"));
    }

    [Fact]
    public async Task AddAsync_DuplicateCpf_ThrowsAndSavesNothing()
    {
        var first = NewAccount("390.533.447-05");
        await AddAsync(first);
        var second = NewAccount("390.533.447-05");

        await using (var context = fixture.CreateContext())
        {
            var repository = new AccountRepository(context);
            Assert.True(await repository.ExistsByCpfAsync(second.Cpf, CancellationToken.None));
            await Assert.ThrowsAsync<DuplicateCpfException>(
                () => repository.AddAsync(second, CancellationToken.None));
            Assert.Empty(context.ChangeTracker.Entries());
        }

        await using var verification = fixture.CreateContext();
        Assert.Equal(1, await verification.Accounts.IgnoreQueryFilters().CountAsync(a => a.Cpf == first.Cpf));
        Assert.Empty(await MessagesOfAsync(second.Id));
    }

    private static Account NewAccount(string cpf) =>
        Account.Create(FullName.Create("Maria da Silva"), Cpf.Create(cpf), Now);

    private async Task AddAsync(Account account)
    {
        await using var context = fixture.CreateContext();
        await new AccountRepository(context).AddAsync(account, CancellationToken.None);
    }

    private async Task<List<OutboxMessage>> MessagesOfAsync(Guid accountId)
    {
        await using var context = fixture.CreateContext();
        var messages = await context.OutboxMessages.OrderBy(m => m.CreatedAt).ToListAsync();

        return messages.Where(m => m.Content.Contains(accountId.ToString())).ToList();
    }

    private async Task AssertUpdatedAsync(Guid id)
    {
        await using var context = fixture.CreateContext();
        var stored = (await new AccountRepository(context).GetByIdAsync(id, CancellationToken.None))!;
        Assert.Equal("Maria Souza", stored.HolderName.Value);
        Assert.Equal(AccountStatus.Inactive, stored.Status);
        Assert.Equal(Now.AddHours(1), stored.UpdatedAt);
        Assert.Equal(["AccountCreated", "AccountUpdated"], (await MessagesOfAsync(id)).Select(m => m.Type));
    }
}
