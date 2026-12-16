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
    public async Task UpdateAsync_UntrackedAccount_ThrowsWithoutSaving()
    {
        var account = NewAccount("123.456.789-09");
        await AddAsync(account);
        account.Update(FullName.Create("Maria Souza"), AccountStatus.Inactive, Now.AddHours(1));

        await using (var context = fixture.CreateContext())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => new AccountRepository(context).UpdateAsync(account, CancellationToken.None));
        }

        await using var verification = fixture.CreateContext();
        var stored = (await new AccountRepository(verification).GetByIdAsync(account.Id, CancellationToken.None))!;
        Assert.Equal("Maria da Silva", stored.HolderName.Value);
        Assert.Equal(["AccountCreated"], (await MessagesOfAsync(account.Id)).Select(m => m.Type));
    }

    [Fact]
    public async Task UpdateAsync_ChangedByAnotherRequest_ThrowsConflictAndKeepsTheOtherChange()
    {
        var account = NewAccount(NewCpf());
        await AddAsync(account);

        await using var patchContext = fixture.CreateContext();
        var patchRepository = new AccountRepository(patchContext);
        var readByPatch = (await patchRepository.GetByIdAsync(account.Id, CancellationToken.None))!;
        readByPatch.Update(null, AccountStatus.Inactive, Now.AddHours(1));
        await patchRepository.UpdateAsync(readByPatch, CancellationToken.None);

        await using (var deleteContext = fixture.CreateContext())
        {
            var deleteRepository = new AccountRepository(deleteContext);
            var readByDelete = (await deleteRepository.GetByIdAsync(account.Id, CancellationToken.None))!;
            readByDelete.Delete(Now.AddHours(2));
            await deleteRepository.UpdateAsync(readByDelete, CancellationToken.None);
        }

        // The PATCH request read the row before the delete and now tries to make it Active again.
        readByPatch.Update(null, AccountStatus.Active, Now.AddHours(3));
        await Assert.ThrowsAsync<ConcurrencyConflictException>(
            () => patchRepository.UpdateAsync(readByPatch, CancellationToken.None));
        Assert.Equal(EntityState.Detached, patchContext.Entry(readByPatch).State);
        Assert.DoesNotContain(patchContext.ChangeTracker.Entries(), entry => entry.State != EntityState.Unchanged);

        await using var verification = fixture.CreateContext();
        var row = await verification.Accounts.IgnoreQueryFilters().SingleAsync(a => a.Id == account.Id);
        Assert.Equal(AccountStatus.Inactive, row.Status);
        Assert.Equal(Now.AddHours(2), row.DeletedAt);
        Assert.Equal(
            ["AccountCreated", "AccountUpdated", "AccountDeleted"],
            (await MessagesOfAsync(account.Id)).Select(m => m.Type));
    }

    [Fact]
    public async Task AddAsync_DatesWithOffset_AreSavedAsTheSameInstantInUtc()
    {
        var brasilia = new DateTimeOffset(2026, 12, 16, 10, 20, 0, TimeSpan.FromHours(-3));
        var account = Account.Create(FullName.Create("Maria da Silva"), Cpf.Create(NewCpf()), brasilia);

        await AddAsync(account);

        await using var context = fixture.CreateContext();
        var stored = (await new AccountRepository(context).GetByIdAsync(account.Id, CancellationToken.None))!;
        Assert.Equal(brasilia, stored.CreatedAt);
        Assert.Equal(TimeSpan.Zero, stored.CreatedAt.Offset);
    }

    [Fact]
    public async Task AddAsync_SaveFails_StopsTrackingOutboxMessagesAndKeepsEvents()
    {
        var account = NewAccount(NewCpf());
        await using var context = fixture.CreateContext();
        var repository = new AccountRepository(context);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => repository.AddAsync(account, new CancellationToken(canceled: true)));

        Assert.Empty(context.ChangeTracker.Entries<OutboxMessage>());
        Assert.Single(account.DomainEvents);

        await repository.AddAsync(account, CancellationToken.None);
        Assert.Single(await MessagesOfAsync(account.Id));
    }

    [Fact]
    public async Task UpdateAsync_DeletedAccount_KeepsRowHidesItAndFreesCpf()
    {
        var account = NewAccount("987.654.321-00");
        await AddAsync(account);

        await using (var context = fixture.CreateContext())
        {
            var repository = new AccountRepository(context);
            var stored = (await repository.GetByIdAsync(account.Id, CancellationToken.None))!;
            stored.Delete(Now.AddHours(1));
            await repository.UpdateAsync(stored, CancellationToken.None);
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

    // A valid CPF that no other test uses: 9 random digits plus the two check digits.
    private static string NewCpf()
    {
        var digits = Enumerable.Range(0, 9).Select(_ => Random.Shared.Next(10)).ToList();

        for (var position = 9; position <= 10; position++)
        {
            var sum = digits.Select((digit, i) => digit * (position + 1 - i)).Sum();
            var remainder = sum % 11;
            digits.Add(remainder < 2 ? 0 : 11 - remainder);
        }

        return string.Concat(digits);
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
