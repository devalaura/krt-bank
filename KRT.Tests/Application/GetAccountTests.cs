using KRT.Application.Abstractions;
using KRT.Application.Accounts;
using KRT.Application.Exceptions;
using KRT.Domain.Accounts;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace KRT.Tests.Application;

public class GetAccountTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 13, 20, 0, TimeSpan.Zero);

    private readonly IAccountRepository _repository = Substitute.For<IAccountRepository>();
    private readonly ICacheService _cache = Substitute.For<ICacheService>();
    private readonly TimeProvider _timeProvider = Substitute.For<TimeProvider>();
    private readonly GetAccount _getAccount;
    private readonly Account _account =
        Account.Create(FullName.Create("Maria da Silva"), Cpf.Create("529.982.247-25"), Now);

    public GetAccountTests()
    {
        _timeProvider.GetUtcNow().Returns(Now);
        _getAccount = new GetAccount(_repository, _cache, _timeProvider, Substitute.For<ILogger<GetAccount>>());
    }

    private string Key => $"account:v1:{_account.Id}";

    [Fact]
    public async Task ExecuteAsync_CacheHit_DoesNotCallRepository()
    {
        var cached = AccountResponse.From(_account);
        _cache.GetAsync<CachedAccount>(Key, Arg.Any<CancellationToken>()).Returns(new CachedAccount(cached));

        var response = await ExecuteAsync();

        Assert.Equal(cached, response);
        Assert.Empty(_repository.ReceivedCalls());
    }

    [Fact]
    public async Task ExecuteAsync_CachedAsDeleted_ThrowsWithoutCallingRepository()
    {
        _cache.GetAsync<CachedAccount>(Key, Arg.Any<CancellationToken>()).Returns(new CachedAccount(null));

        await Assert.ThrowsAsync<AccountNotFoundException>(ExecuteAsync);

        Assert.Empty(_repository.ReceivedCalls());
    }

    [Fact]
    public async Task ExecuteAsync_CacheMiss_ReadsRepositoryAndFillsEmptyKeyUntilMidnight()
    {
        SetupAccount();

        var response = await ExecuteAsync();

        Assert.Equal(AccountResponse.From(_account), response);
        Assert.Equal("***.982.247-**", response.Cpf);
        await _cache.Received(1).SetIfAbsentAsync(
            Key,
            new CachedAccount(response),
            new DateTimeOffset(2026, 12, 17, 3, 0, 0, TimeSpan.Zero),
            Arg.Any<CancellationToken>());
        await _cache.DidNotReceive().SetAsync(
            Arg.Any<string>(), Arg.Any<CachedAccount>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_CacheReadFails_ReturnsFromRepository()
    {
        SetupAccount();
        _cache.GetAsync<CachedAccount>(Key, Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException());

        var response = await ExecuteAsync();

        Assert.Equal(AccountResponse.From(_account), response);
    }

    [Fact]
    public async Task ExecuteAsync_CacheWriteFails_ReturnsFromRepository()
    {
        SetupAccount();
        _cache.SetIfAbsentAsync(Key, Arg.Any<CachedAccount>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException());

        var response = await ExecuteAsync();

        Assert.Equal(AccountResponse.From(_account), response);
    }

    [Fact]
    public async Task ExecuteAsync_CacheTimesOut_ReturnsFromRepository()
    {
        SetupAccount();
        _cache.GetAsync<CachedAccount>(Key, Arg.Any<CancellationToken>())
            .ThrowsAsync(new TaskCanceledException());

        var response = await ExecuteAsync();

        Assert.Equal(AccountResponse.From(_account), response);
    }

    [Fact]
    public async Task ExecuteAsync_UnknownId_ThrowsAndDoesNotCache()
    {
        await Assert.ThrowsAsync<AccountNotFoundException>(ExecuteAsync);

        await _cache.DidNotReceive().SetIfAbsentAsync(
            Arg.Any<string>(), Arg.Any<CachedAccount>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    private void SetupAccount() =>
        _repository.GetByIdAsync(_account.Id, Arg.Any<CancellationToken>()).Returns(_account);

    private Task<AccountResponse> ExecuteAsync() => _getAccount.ExecuteAsync(_account.Id, CancellationToken.None);
}
