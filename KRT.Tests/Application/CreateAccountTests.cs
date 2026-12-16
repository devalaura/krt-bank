using KRT.Application.Accounts;
using KRT.Application.Exceptions;
using KRT.Domain.Accounts;
using KRT.Domain.Events;
using KRT.Domain.Exceptions;
using NSubstitute;

namespace KRT.Tests.Application;

public class CreateAccountTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 13, 20, 0, TimeSpan.Zero);

    private readonly IAccountRepository _repository = Substitute.For<IAccountRepository>();
    private readonly TimeProvider _timeProvider = Substitute.For<TimeProvider>();
    private readonly CreateAccount _createAccount;

    public CreateAccountTests()
    {
        _timeProvider.GetUtcNow().Returns(Now);
        _createAccount = new CreateAccount(_repository, _timeProvider);
    }

    [Fact]
    public async Task ExecuteAsync_ValidData_SavesActiveAccountWithAccountCreated()
    {
        Account? saved = null;
        await _repository.AddAsync(Arg.Do<Account>(account => saved = account), Arg.Any<CancellationToken>());

        var response = await ExecuteAsync("Maria da Silva", "529.982.247-25");

        await _repository.Received(1).AddAsync(Arg.Any<Account>(), Arg.Any<CancellationToken>());
        Assert.NotNull(saved);
        Assert.Equal(AccountStatus.Active, saved.Status);
        Assert.IsType<AccountCreated>(Assert.Single(saved.DomainEvents));
        Assert.Equal(new AccountResponse(saved.Id, "Maria da Silva", "***.982.247-**", "Active", Now, null), response);
    }

    [Theory]
    [InlineData("Maria", "529.982.247-25")]
    [InlineData(null, "529.982.247-25")]
    [InlineData("Maria da Silva", "529.982.247-00")]
    [InlineData("Maria da Silva", null)]
    public async Task ExecuteAsync_InvalidData_DoesNotAccessRepository(string? holderName, string? cpf)
    {
        await Assert.ThrowsAsync<DomainException>(() => ExecuteAsync(holderName, cpf));

        Assert.Empty(_repository.ReceivedCalls());
    }

    [Fact]
    public async Task ExecuteAsync_DuplicateCpf_ThrowsWithoutSaving()
    {
        _repository.ExistsByCpfAsync(Cpf.Create("52998224725"), Arg.Any<CancellationToken>()).Returns(true);

        var exception = await Assert.ThrowsAsync<DuplicateCpfException>(
            () => ExecuteAsync("Maria da Silva", "529.982.247-25"));

        Assert.Equal("An account with this CPF already exists.", exception.Message);
        await _repository.DidNotReceive().AddAsync(Arg.Any<Account>(), Arg.Any<CancellationToken>());
    }

    private Task<AccountResponse> ExecuteAsync(string? holderName, string? cpf)
    {
        return _createAccount.ExecuteAsync(new CreateAccountRequest(holderName, cpf), CancellationToken.None);
    }
}
