using KRT.Domain.Accounts;
using KRT.Domain.Events;
using KRT.Domain.Exceptions;

namespace KRT.Tests.Domain;

public class AccountTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 16, 13, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = CreatedAt.AddHours(1);

    [Fact]
    public void Create_ValidData_StartsActiveAndRaisesAccountCreated()
    {
        var holderName = FullName.Create("Maria da Silva");
        var cpf = Cpf.Create("529.982.247-25");

        var account = Account.Create(holderName, cpf, CreatedAt);

        Assert.NotEqual(Guid.Empty, account.Id);
        Assert.Equal(holderName, account.HolderName);
        Assert.Equal(cpf, account.Cpf);
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.Equal(CreatedAt, account.CreatedAt);
        Assert.Null(account.UpdatedAt);
        Assert.Null(account.DeletedAt);
        Assert.False(account.IsDeleted);
        var created = Assert.IsType<AccountCreated>(Assert.Single(account.DomainEvents));
        AssertEvent(created, account, AccountStatus.Active, CreatedAt);
    }

    [Fact]
    public void Update_NewName_ChangesNameAndRaisesAccountUpdated()
    {
        var account = CreateAccount();
        var newName = FullName.Create("Maria Souza");

        var changed = account.Update(newName, null, Later);

        Assert.True(changed);
        Assert.Equal(newName, account.HolderName);
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.Equal(Later, account.UpdatedAt);
        var updated = Assert.IsType<AccountUpdated>(Assert.Single(account.DomainEvents));
        AssertEvent(updated, account, AccountStatus.Active, Later);
    }

    [Fact]
    public void Update_InactiveStatus_InactivatesAccount()
    {
        var account = CreateAccount();

        var changed = account.Update(null, AccountStatus.Inactive, Later);

        Assert.True(changed);
        Assert.Equal(AccountStatus.Inactive, account.Status);
        Assert.Equal(Later, account.UpdatedAt);
        var updated = Assert.IsType<AccountUpdated>(Assert.Single(account.DomainEvents));
        AssertEvent(updated, account, AccountStatus.Inactive, Later);
    }

    [Fact]
    public void Update_ActiveStatus_ReactivatesAccount()
    {
        var account = CreateAccount();
        account.Update(null, AccountStatus.Inactive, Later);
        account.ClearDomainEvents();

        var changed = account.Update(null, AccountStatus.Active, Later.AddHours(1));

        Assert.True(changed);
        Assert.Equal(AccountStatus.Active, account.Status);
        var updated = Assert.IsType<AccountUpdated>(Assert.Single(account.DomainEvents));
        AssertEvent(updated, account, AccountStatus.Active, Later.AddHours(1));
    }

    [Fact]
    public void Update_NameAndStatus_RaisesSingleEvent()
    {
        var account = CreateAccount();

        account.Update(FullName.Create("Maria Souza"), AccountStatus.Inactive, Later);

        Assert.IsType<AccountUpdated>(Assert.Single(account.DomainEvents));
    }

    [Fact]
    public void Update_SameValues_ChangesNothing()
    {
        var account = CreateAccount();

        var changed = account.Update(FullName.Create("Maria da Silva"), AccountStatus.Active, Later);

        Assert.False(changed);
        Assert.Null(account.UpdatedAt);
        Assert.Empty(account.DomainEvents);
    }

    [Fact]
    public void Update_UndefinedStatus_ThrowsDomainException()
    {
        var account = CreateAccount();

        Assert.Throws<DomainException>(() => account.Update(null, (AccountStatus)99, Later));
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.Empty(account.DomainEvents);
    }

    [Fact]
    public void Delete_MarksAsDeletedAndRaisesAccountDeleted()
    {
        var account = CreateAccount();

        account.Delete(Later);

        Assert.True(account.IsDeleted);
        Assert.Equal(Later, account.DeletedAt);
        Assert.Equal(Later, account.UpdatedAt);
        Assert.Equal(AccountStatus.Inactive, account.Status);
        var deleted = Assert.IsType<AccountDeleted>(Assert.Single(account.DomainEvents));
        AssertEvent(deleted, account, AccountStatus.Inactive, Later);
    }

    [Fact]
    public void Update_DeletedAccount_ThrowsDomainException()
    {
        var account = CreateAccount();
        account.Delete(Later);

        Assert.Throws<DomainException>(() => account.Update(FullName.Create("Maria Souza"), null, Later));
    }

    [Fact]
    public void Delete_DeletedAccount_ThrowsDomainException()
    {
        var account = CreateAccount();
        account.Delete(Later);

        Assert.Throws<DomainException>(() => account.Delete(Later.AddHours(1)));
        Assert.Equal(Later, account.DeletedAt);
    }

    [Fact]
    public void Create_NullHolderName_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => Account.Create(null!, Cpf.Create("529.982.247-25"), CreatedAt));
    }

    [Fact]
    public void Create_NullCpf_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => Account.Create(FullName.Create("Maria da Silva"), null!, CreatedAt));
    }

    [Fact]
    public void Update_DateBeforeCreation_ThrowsDomainException()
    {
        var account = CreateAccount();

        Assert.Throws<DomainException>(() => account.Update(null, AccountStatus.Inactive, CreatedAt.AddSeconds(-1)));
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.Empty(account.DomainEvents);
    }

    [Fact]
    public void Update_DateBeforeLastUpdate_ThrowsDomainException()
    {
        var account = CreateAccount();
        account.Update(null, AccountStatus.Inactive, Later);

        Assert.Throws<DomainException>(() => account.Update(null, AccountStatus.Active, Later.AddSeconds(-1)));
    }

    [Fact]
    public void Delete_DateBeforeLastChange_ThrowsDomainException()
    {
        var account = CreateAccount();

        Assert.Throws<DomainException>(() => account.Delete(CreatedAt.AddSeconds(-1)));
        Assert.False(account.IsDeleted);
    }

    [Theory]
    [InlineData(typeof(AccountCreated))]
    [InlineData(typeof(AccountUpdated))]
    [InlineData(typeof(AccountDeleted))]
    public void Events_DoNotCarryNameOrCpf(Type eventType)
    {
        var properties = eventType.GetProperties().Select(property => property.Name).Order();

        Assert.Equal(["AccountId", "EventId", "OccurredAt", "Status"], properties);
    }

    [Fact]
    public void ClearDomainEvents_EmptiesList()
    {
        var account = Account.Create(FullName.Create("Maria da Silva"), Cpf.Create("529.982.247-25"), CreatedAt);

        account.ClearDomainEvents();

        Assert.Empty(account.DomainEvents);
    }

    private static Account CreateAccount()
    {
        var account = Account.Create(FullName.Create("Maria da Silva"), Cpf.Create("529.982.247-25"), CreatedAt);
        account.ClearDomainEvents();

        return account;
    }

    private static void AssertEvent(IDomainEvent domainEvent, Account account, AccountStatus status, DateTimeOffset occurredAt)
    {
        Assert.NotEqual(Guid.Empty, domainEvent.EventId);
        Assert.Equal(account.Id, domainEvent.AccountId);
        Assert.Equal(status, domainEvent.Status);
        Assert.Equal(occurredAt, domainEvent.OccurredAt);
    }
}
