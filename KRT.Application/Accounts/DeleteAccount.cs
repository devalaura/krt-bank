using KRT.Application.Abstractions;
using KRT.Application.Exceptions;
using KRT.Domain.Accounts;
using Microsoft.Extensions.Logging;

namespace KRT.Application.Accounts;

public class DeleteAccount(
    IAccountRepository repository,
    ICacheService cache,
    TimeProvider timeProvider,
    ILogger<DeleteAccount> logger)
{
    public async Task ExecuteAsync(Guid id, CancellationToken ct)
    {
        var account = await repository.GetByIdAsync(id, ct) ?? throw new AccountNotFoundException(id);
        var now = ChangeTime.For(account, timeProvider);

        account.Delete(now);

        await repository.UpdateAsync(account, ct);
        await cache.WriteAfterChangeAsync(id, new CachedAccount(null), now, timeProvider, logger);
    }
}
