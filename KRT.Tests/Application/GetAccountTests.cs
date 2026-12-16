using System.Globalization;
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

    private string Key => $"account:{_account.Id}";

    [Fact]
    public async Task ExecuteAsync_CacheHit_DoesNotCallRepository()
    {
        var cached = AccountResponse.From(_account);
        _cache.GetAsync<AccountResponse>(Key, Arg.Any<CancellationToken>()).Returns(cached);

        var response = await ExecuteAsync();

        Assert.Equal(cached, response);
        Assert.Empty(_repository.ReceivedCalls());
    }

    [Fact]
    public async Task ExecuteAsync_CacheMiss_ReadsRepositoryAndCachesUntilMidnight()
    {
        SetupAccount();

        var response = await ExecuteAsync();

        Assert.Equal(AccountResponse.From(_account), response);
        Assert.Equal("***.982.247-**", response.Cpf);
        await _cache.Received(1).SetAsync(
            Key, response, new DateTimeOffset(2026, 12, 17, 3, 0, 0, TimeSpan.Zero), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_CacheReadFails_ReturnsFromRepository()
    {
        SetupAccount();
        _cache.GetAsync<AccountResponse>(Key, Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException());

        var response = await ExecuteAsync();

        Assert.Equal(AccountResponse.From(_account), response);
    }

    [Fact]
    public async Task ExecuteAsync_CacheWriteFails_ReturnsFromRepository()
    {
        SetupAccount();
        _cache.SetAsync(Key, Arg.Any<AccountResponse>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException());

        var response = await ExecuteAsync();

        Assert.Equal(AccountResponse.From(_account), response);
    }

    [Fact]
    public async Task ExecuteAsync_CacheTimesOut_ReturnsFromRepository()
    {
        SetupAccount();
        _cache.GetAsync<AccountResponse>(Key, Arg.Any<CancellationToken>())
            .ThrowsAsync(new TaskCanceledException());

        var response = await ExecuteAsync();

        Assert.Equal(AccountResponse.From(_account), response);
    }

    [Fact]
    public async Task ExecuteAsync_UnknownId_ThrowsAndDoesNotCache()
    {
        await Assert.ThrowsAsync<AccountNotFoundException>(ExecuteAsync);

        await _cache.DidNotReceive().SetAsync(
            Arg.Any<string>(), Arg.Any<AccountResponse>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("2026-12-16T13:20:00Z", "2026-12-17T03:00:00Z")]
    [InlineData("2026-12-17T02:30:00Z", "2026-12-17T03:00:00Z")]
    [InlineData("2026-12-17T03:00:00Z", "2026-12-18T03:00:00Z")]
    public void NextMidnightInBrasilia_ReturnsStartOfNextDay(string now, string expected)
    {
        var result = GetAccount.NextMidnightInBrasilia(Parse(now));

        Assert.Equal(Parse(expected), result);
    }

    [Fact]
    public void NextMidnightInBrasilia_MidnightSkippedByDaylightSaving_DoesNotThrow()
    {
        var now = Parse("2018-11-03T15:00:00Z");

        var result = GetAccount.NextMidnightInBrasilia(now);

        Assert.True(result > now);
    }

    private static DateTimeOffset Parse(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture);

    private void SetupAccount() =>
        _repository.GetByIdAsync(_account.Id, Arg.Any<CancellationToken>()).Returns(_account);

    private Task<AccountResponse> ExecuteAsync() => _getAccount.ExecuteAsync(_account.Id, CancellationToken.None);
}
