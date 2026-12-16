using KRT.Application.Exceptions;
using KRT.Domain.Accounts;

namespace KRT.Application.Accounts;

public class CreateAccount(IAccountRepository repository, TimeProvider timeProvider)
{
    public async Task<AccountResponse> ExecuteAsync(CreateAccountRequest request, CancellationToken ct)
    {
        var holderName = FullName.Create(request.HolderName);
        var cpf = Cpf.Create(request.Cpf);

        if (await repository.ExistsByCpfAsync(cpf, ct))
        {
            throw new DuplicateCpfException();
        }

        var account = Account.Create(holderName, cpf, timeProvider.GetUtcNow());
        await repository.AddAsync(account, ct);

        return AccountResponse.From(account);
    }
}
