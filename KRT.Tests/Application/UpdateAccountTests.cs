using KRT.Application.Abstractions;
using KRT.Application.Accounts;
using KRT.Application.Exceptions;
using KRT.Domain.Accounts;
using KRT.Domain.Events;
using KRT.Domain.Exceptions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace KRT.Tests.Application;

public class UpdateAccountTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 16, 13, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = CreatedAt.AddHours(1);
    private static readonly DateTimeOffset NextMidnight = new(2026, 12, 17, 3, 0, 0, TimeSpan.Zero);

    private readonly IAccountRepository _repository = Substitute.For<IAccountRepository>();
    private readonly ICacheService _cache = Substitute.For<ICacheService>();
    private readonly TimeProvider _timeProvider = Substitute.For<TimeProvider>().FireTimersAtOnce();
    private readonly UpdateAccount _updateAccount;
    private readonly Account _account =
        Account.Create(FullName.Create("Maria da Silva"), Cpf.Create("529.982.247-25"), CreatedAt);

    public UpdateAccountTests()
    {
        _account.ClearDomainEvents();
        _repository.GetByIdAsync(_account.Id, Arg.Any<CancellationToken>()).Returns(_account);
        _timeProvider.GetUtcNow().Returns(Now);
        _updateAccount = new UpdateAccount(
            _repository, _cache, _timeProvider, Substitute.For<ILogger<UpdateAccount>>());
    }

    [Fact]
    public async Task ExecuteAsync_OnlyName_ChangesNameSavesAndCachesNewResponse()
    {
        var response = await ExecuteAsync("Maria Souza", null);

        Assert.Equal("Maria Souza", response.HolderName);
        Assert.Equal("Active", response.Status);
        Assert.Equal(Now, response.UpdatedAt);
        Assert.IsType<AccountUpdated>(Assert.Single(_account.DomainEvents));
        Received.InOrder(() =>
        {
            _repository.UpdateAsync(_account, Arg.Any<CancellationToken>());
            _cache.SetAsync($"account:v1:{_account.Id}", new CachedAccount(response), NextMidnight, CancellationToken.None);
        });
    }

    [Theory]
    [InlineData("inactive")]
    [InlineData("INACTIVE")]
    [InlineData(" Inactive ")]
    public async Task ExecuteAsync_OnlyStatus_ChangesStatusIgnoringCaseAndSpaces(string status)
    {
        var response = await ExecuteAsync(null, status);

        Assert.Equal("Inactive", response.Status);
        Assert.Equal("Maria da Silva", response.HolderName);
        await _repository.Received(1).UpdateAsync(_account, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_NameAndStatus_RaisesSingleEvent()
    {
        await ExecuteAsync("Maria Souza", "Inactive");

        Assert.IsType<AccountUpdated>(Assert.Single(_account.DomainEvents));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, "1")]
    [InlineData(null, "2")]
    [InlineData(null, "Blocked")]
    [InlineData(null, "")]
    [InlineData(null, "   ")]
    [InlineData("Maria Souza", "Active,Inactive")]
    public async Task ExecuteAsync_InvalidRequest_DoesNotAccessRepository(string? holderName, string? status)
    {
        await Assert.ThrowsAsync<ValidationException>(() => ExecuteAsync(holderName, status));

        Assert.Empty(_repository.ReceivedCalls());
    }

    [Fact]
    public async Task ExecuteAsync_InvalidName_DoesNotAccessRepository()
    {
        await Assert.ThrowsAsync<DomainException>(() => ExecuteAsync("Maria", null));

        Assert.Empty(_repository.ReceivedCalls());
    }

    [Fact]
    public async Task ExecuteAsync_SameValues_DoesNotSaveNorTouchCache()
    {
        var response = await ExecuteAsync("Maria da Silva", "active");

        Assert.Null(response.UpdatedAt);
        Assert.Empty(_account.DomainEvents);
        await _repository.DidNotReceive().UpdateAsync(Arg.Any<Account>(), Arg.Any<CancellationToken>());
        Assert.Empty(_cache.ReceivedCalls());
    }

    [Fact]
    public async Task ExecuteAsync_ClockBehindLastChange_UsesLastChangeTime()
    {
        await ExecuteAsync("Maria Souza", null);
        _timeProvider.GetUtcNow().Returns(Now.AddMilliseconds(-5));

        var response = await ExecuteAsync(null, "Inactive");

        Assert.Equal("Inactive", response.Status);
        Assert.Equal(Now, response.UpdatedAt);
    }

    [Fact]
    public async Task ExecuteAsync_UnknownId_ThrowsWithoutChanges()
    {
        await Assert.ThrowsAsync<AccountNotFoundException>(() => _updateAccount.ExecuteAsync(
            Guid.NewGuid(), new UpdateAccountRequest("Maria Souza", null), CancellationToken.None));

        await _repository.DidNotReceive().UpdateAsync(Arg.Any<Account>(), Arg.Any<CancellationToken>());
        Assert.Empty(_cache.ReceivedCalls());
    }

    [Fact]
    public async Task ExecuteAsync_CacheWriteFails_DoesNotFail()
    {
        _cache.SetAsync(Arg.Any<string>(), Arg.Any<CachedAccount>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException());

        var response = await ExecuteAsync("Maria Souza", null);

        Assert.Equal("Maria Souza", response.HolderName);
    }

    [Fact]
    public async Task ExecuteAsync_RequestCancelledAfterSave_StillWritesCache()
    {
        using var cancellation = new CancellationTokenSource();
        _repository.When(repository => repository.UpdateAsync(_account, cancellation.Token))
            .Do(_ => cancellation.Cancel());

        await _updateAccount.ExecuteAsync(
            _account.Id, new UpdateAccountRequest("Maria Souza", null), cancellation.Token);

        await _cache.Received(1).SetAsync(
            $"account:v1:{_account.Id}", Arg.Any<CachedAccount>(), NextMidnight, CancellationToken.None);
    }

    private Task<AccountResponse> ExecuteAsync(string? holderName, string? status)
    {
        return _updateAccount.ExecuteAsync(
            _account.Id, new UpdateAccountRequest(holderName, status), CancellationToken.None);
    }
}
