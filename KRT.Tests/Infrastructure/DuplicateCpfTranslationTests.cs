using KRT.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace KRT.Tests.Infrastructure;

public class DuplicateCpfTranslationTests
{
    [Theory]
    [InlineData("23505", "IX_Accounts_Cpf", true)]
    [InlineData("23505", "PK_Accounts", false)]
    [InlineData("23502", "IX_Accounts_Cpf", false)]
    public void IsDuplicateCpf_MatchesOnlyTheCpfIndexViolation(string sqlState, string constraint, bool expected)
    {
        var postgres = new PostgresException("error", "ERROR", "ERROR", sqlState, constraintName: constraint);

        Assert.Equal(expected, AccountRepository.IsDuplicateCpf(new DbUpdateException("error", postgres)));
    }

    [Fact]
    public void IsDuplicateCpf_OtherInnerException_ReturnsFalse()
    {
        Assert.False(AccountRepository.IsDuplicateCpf(new DbUpdateException("error", new TimeoutException())));
    }
}
