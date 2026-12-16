namespace KRT.Domain.Accounts;

public interface IAccountRepository
{
    /// <summary>Returns the account only if it is not deleted.</summary>
    Task<Account?> GetByIdAsync(Guid id, CancellationToken ct);

    /// <summary>Considers only accounts that are not deleted.</summary>
    Task<bool> ExistsByCpfAsync(Cpf cpf, CancellationToken ct);

    Task AddAsync(Account account, CancellationToken ct);

    Task UpdateAsync(Account account, CancellationToken ct);
}
