using Npgsql;

namespace KRT.Infrastructure.Persistence;

internal static class DatabaseFailure
{
    // A PostgresException is an answer from the server; any other NpgsqlException means
    // the server could not be reached. EF may wrap either one.
    public static bool IsUnavailable(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                // A canceled request is not a database failure, whatever it wraps.
                case OperationCanceledException:
                case PostgresException:
                    return false;
                case NpgsqlException:
                    return true;
            }
        }

        return false;
    }
}
