namespace KRT.Application.Exceptions;

public class AccountNotFoundException : Exception
{
    public AccountNotFoundException(Guid id)
        : base("Account not found.")
    {
        AccountId = id;
    }

    public Guid AccountId { get; }
}
