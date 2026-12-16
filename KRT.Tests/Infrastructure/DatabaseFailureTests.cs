using System.Net.Sockets;
using KRT.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace KRT.Tests.Infrastructure;

public class DatabaseFailureTests
{
    private static readonly NpgsqlException ConnectionFailure = new("Failed to connect", new SocketException());

    [Fact]
    public void IsUnavailable_ConnectionFailure_ReturnsTrue()
    {
        Assert.True(DatabaseFailure.IsUnavailable(ConnectionFailure));
    }

    [Fact]
    public void IsUnavailable_WrappedConnectionFailure_ReturnsTrue()
    {
        var wrapped = new InvalidOperationException("transient", new DbUpdateException("save", ConnectionFailure));

        Assert.True(DatabaseFailure.IsUnavailable(wrapped));
    }

    [Fact]
    public void IsUnavailable_ServerError_ReturnsFalse()
    {
        var serverError = new PostgresException("error", "ERROR", "ERROR", PostgresErrorCodes.UndefinedTable);

        Assert.False(DatabaseFailure.IsUnavailable(new DbUpdateException("save", serverError)));
    }

    [Fact]
    public void IsUnavailable_Cancellation_ReturnsFalse()
    {
        Assert.False(DatabaseFailure.IsUnavailable(new OperationCanceledException("canceled", ConnectionFailure)));
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(TimeoutException))]
    public void IsUnavailable_UnrelatedException_ReturnsFalse(Type type)
    {
        Assert.False(DatabaseFailure.IsUnavailable((Exception)Activator.CreateInstance(type)!));
    }
}
