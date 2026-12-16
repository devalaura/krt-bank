using KRT.Application.Exceptions;
using KRT.Domain.Accounts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace KRT.Infrastructure.Persistence;

public class AccountRepository(KrtDbContext context) : IAccountRepository
{
    public Task<Account?> GetByIdAsync(Guid id, CancellationToken ct) =>
        ExecuteAsync(() => context.Accounts.FirstOrDefaultAsync(a => a.Id == id, ct));

    public Task<bool> ExistsByCpfAsync(Cpf cpf, CancellationToken ct) =>
        ExecuteAsync(() => context.Accounts.AnyAsync(a => a.Cpf == cpf, ct));

    public Task AddAsync(Account account, CancellationToken ct)
    {
        context.Accounts.Add(account);

        return ExecuteAsync(async () =>
        {
            await SaveWithEventsAsync(account, ct);

            return true;
        });
    }

    // The account must come from GetByIdAsync on this repository: the row version read with it
    // is what detects a change made by another request in the meantime.
    public Task UpdateAsync(Account account, CancellationToken ct)
    {
        if (context.Entry(account).State == EntityState.Detached)
        {
            throw new InvalidOperationException("The account must be read by this repository before it is updated.");
        }

        return ExecuteAsync(async () =>
        {
            await SaveWithEventsAsync(account, ct);

            return true;
        });
    }

    internal static bool IsDuplicateCpf(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: AccountConfiguration.CpfIndexName
        };

    private static async Task<T> ExecuteAsync<T>(Func<Task<T>> operation)
    {
        try
        {
            return await operation();
        }
        catch (Exception exception) when (DatabaseFailure.IsUnavailable(exception))
        {
            throw new DatabaseUnavailableException(exception);
        }
    }

    // A single SaveChanges runs in one transaction, so the account and its events are saved together.
    private async Task SaveWithEventsAsync(Account account, CancellationToken ct)
    {
        var messages = account.DomainEvents.Select(OutboxMessageFactory.From).ToList();
        context.OutboxMessages.AddRange(messages);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (Exception exception)
        {
            // Nothing was saved. The events stay on the account, so the messages are created
            // again on a new attempt instead of being inserted twice.
            messages.ForEach(message => context.Entry(message).State = EntityState.Detached);

            switch (exception)
            {
                case DbUpdateConcurrencyException:
                    context.Entry(account).State = EntityState.Detached;
                    throw new ConcurrencyConflictException();
                case DbUpdateException update when IsDuplicateCpf(update):
                    context.Entry(account).State = EntityState.Detached;
                    throw new DuplicateCpfException();
                default:
                    throw;
            }
        }

        account.ClearDomainEvents();
    }
}
