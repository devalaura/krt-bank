using KRT.Application.Abstractions;
using KRT.Application.Exceptions;
using KRT.Domain.Accounts;
using Microsoft.Extensions.Logging;

namespace KRT.Application.Accounts;

public class UpdateAccount(
    IAccountRepository repository,
    ICacheService cache,
    TimeProvider timeProvider,
    ILogger<UpdateAccount> logger)
{
    public async Task<AccountResponse> ExecuteAsync(Guid id, UpdateAccountRequest request, CancellationToken ct)
    {
        if (request.HolderName is null && request.Status is null)
        {
            throw new ValidationException("At least one field must be provided.");
        }

        var holderName = request.HolderName is null ? null : FullName.Create(request.HolderName);
        var status = request.Status is null ? (AccountStatus?)null : ParseStatus(request.Status);

        var account = await repository.GetByIdAsync(id, ct) ?? throw new AccountNotFoundException(id);
        var now = ChangeTime.For(account, timeProvider);

        if (!account.Update(holderName, status, now))
        {
            return AccountResponse.From(account);
        }

        await repository.UpdateAsync(account, ct);

        var response = AccountResponse.From(account);
        await cache.WriteAfterChangeAsync(id, new CachedAccount(response), now, timeProvider, logger);

        return response;
    }

    // Enum.TryParse would also accept numbers, such as "1".
    private static AccountStatus ParseStatus(string status)
    {
        var value = status.Trim();

        if (value.Equals(nameof(AccountStatus.Active), StringComparison.OrdinalIgnoreCase))
        {
            return AccountStatus.Active;
        }

        if (value.Equals(nameof(AccountStatus.Inactive), StringComparison.OrdinalIgnoreCase))
        {
            return AccountStatus.Inactive;
        }

        throw new ValidationException("Status must be Active or Inactive.");
    }
}
