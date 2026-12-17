namespace KRT.Application.Exceptions;

/// <summary>The database could not be reached. Maps to 503.</summary>
public class DatabaseUnavailableException : Exception
{
    public DatabaseUnavailableException(Exception innerException)
        : base("The database is unavailable.", innerException)
    {
    }
}
