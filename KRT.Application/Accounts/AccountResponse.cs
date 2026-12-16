using KRT.Domain.Accounts;

namespace KRT.Application.Accounts;

public sealed record AccountResponse(
    Guid Id,
    string HolderName,
    string Cpf,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt)
{
    public static AccountResponse From(Account account)
    {
        return new AccountResponse(
            account.Id,
            account.HolderName.Value,
            account.Cpf.Masked,
            account.Status.ToString(),
            account.CreatedAt,
            account.UpdatedAt);
    }
}
