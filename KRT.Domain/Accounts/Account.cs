using KRT.Domain.Events;
using KRT.Domain.Exceptions;

namespace KRT.Domain.Accounts;

public class Account
{
    private readonly List<IDomainEvent> _domainEvents = [];

    private Account()
    {
    }

    public Guid Id { get; private set; }
    public FullName HolderName { get; private set; } = null!;
    public Cpf Cpf { get; private set; } = null!;
    public AccountStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }
    public bool IsDeleted => DeletedAt is not null;
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    public static Account Create(FullName holderName, Cpf cpf, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(holderName);
        ArgumentNullException.ThrowIfNull(cpf);

        var account = new Account
        {
            Id = Guid.NewGuid(),
            HolderName = holderName,
            Cpf = cpf,
            Status = AccountStatus.Active,
            CreatedAt = now
        };

        account._domainEvents.Add(new AccountCreated(account.Id, account.Status, now));

        return account;
    }

    public bool Update(FullName? holderName, AccountStatus? status, DateTimeOffset now)
    {
        EnsureNotDeleted();
        EnsureNotBeforeLastChange(now);

        if (status is not null && !Enum.IsDefined(status.Value))
        {
            throw new DomainException("Invalid account status.");
        }

        var newHolderName = holderName ?? HolderName;
        var newStatus = status ?? Status;

        if (newHolderName == HolderName && newStatus == Status)
        {
            return false;
        }

        HolderName = newHolderName;
        Status = newStatus;
        UpdatedAt = now;
        _domainEvents.Add(new AccountUpdated(Id, Status, now));

        return true;
    }

    public void Delete(DateTimeOffset now)
    {
        EnsureNotDeleted();
        EnsureNotBeforeLastChange(now);

        Status = AccountStatus.Inactive;
        UpdatedAt = now;
        DeletedAt = now;
        _domainEvents.Add(new AccountDeleted(Id, Status, now));
    }

    public void ClearDomainEvents() => _domainEvents.Clear();

    private void EnsureNotDeleted()
    {
        if (IsDeleted)
        {
            throw new DomainException("Account has been deleted.");
        }
    }

    private void EnsureNotBeforeLastChange(DateTimeOffset now)
    {
        if (now < (UpdatedAt ?? CreatedAt))
        {
            throw new DomainException("Change date cannot be earlier than the account's last change.");
        }
    }
}
