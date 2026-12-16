using KRT.Application.Abstractions;
using KRT.Application.Accounts;
using KRT.Application.Exceptions;
using KRT.Domain.Accounts;
using KRT.Domain.Events;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace KRT.Tests.Application;

public class DeleteAccountTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 16, 13, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = CreatedAt.AddHours(1);

    private readonly IAccountRepository _repository = Substitute.For<IAccountRepository>();
    private readonly ICacheService _cache = Substitute.For<ICacheService>();
    private readonly TimeProvider _timeProvider = Substitute.For<TimeProvider>();
    private readonly DeleteAccount _deleteAccount;
    private readonly Account _account =
        Account.Create(FullName.Create("Maria da Silva"), Cpf.Create("529.982.247-25"), CreatedAt);

    public DeleteAccountTests()
    {
        _account.ClearDomainEvents();
        _repository.GetByIdAsync(_account.Id, Arg.Any<CancellationToken>()).Returns(_account);
        _timeProvider.GetUtcNow().Returns(Now);
        _deleteAccount = new DeleteAccount(
            _repository, _cache, _timeProvider, Substitute.For<ILogger<DeleteAccount>>());
    }

    [Fact]
    public async Task ExecuteAsync_ExistingAccount_SavesLogicalDeletionAndRemovesCache()
    {
        await _deleteAccount.ExecuteAsync(_account.Id, CancellationToken.None);

        Assert.Equal(Now, _account.DeletedAt);
        Assert.Equal(AccountStatus.Inactive, _account.Status);
        Assert.IsType<AccountDeleted>(Assert.Single(_account.DomainEvents));
        Received.InOrder(() =>
        {
            _repository.UpdateAsync(_account, Arg.Any<CancellationToken>());
            _cache.RemoveAsync($"account:{_account.Id}", Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task ExecuteAsync_UnknownId_ThrowsWithoutChanges()
    {
        await Assert.ThrowsAsync<AccountNotFoundException>(
            () => _deleteAccount.ExecuteAsync(Guid.NewGuid(), CancellationToken.None));

        await _repository.DidNotReceive().UpdateAsync(Arg.Any<Account>(), Arg.Any<CancellationToken>());
        Assert.Empty(_cache.ReceivedCalls());
    }

    [Fact]
    public async Task ExecuteAsync_CacheRemoveFails_DoesNotFail()
    {
        _cache.RemoveAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException());

        await _deleteAccount.ExecuteAsync(_account.Id, CancellationToken.None);

        await _repository.Received(1).UpdateAsync(_account, Arg.Any<CancellationToken>());
    }
}
