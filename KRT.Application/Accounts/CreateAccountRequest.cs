namespace KRT.Application.Accounts;

public sealed record CreateAccountRequest(string? HolderName, string? Cpf)
{
    // The generated ToString() would print the full CPF.
    public override string ToString() => nameof(CreateAccountRequest);
}
