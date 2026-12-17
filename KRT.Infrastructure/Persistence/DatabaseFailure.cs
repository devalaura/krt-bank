using Npgsql;

namespace KRT.Infrastructure.Persistence;

internal static class DatabaseFailure
{
    // Any NpgsqlException that is not a PostgresException means the server could not be reached.
    // A PostgresException is an answer from the server: it means unavailable only for the
    // connection (08), insufficient resources (53) and shutdown or startup (57P) classes.
    // EF may wrap either one.
    public static bool IsUnavailable(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                // A canceled request is not a database failure, whatever it wraps.
                case OperationCanceledException:
                    return false;
                case PostgresException postgres:
                    return IsUnavailableState(postgres.SqlState);
                case NpgsqlException:
                    return true;
            }
        }

        return false;
    }

    private static bool IsUnavailableState(string sqlState) =>
        sqlState.StartsWith("08", StringComparison.Ordinal)
        || sqlState.StartsWith("53", StringComparison.Ordinal)
        || sqlState.StartsWith("57P", StringComparison.Ordinal);
}
