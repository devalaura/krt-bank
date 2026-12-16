namespace KRT.Application.Exceptions;

/// <summary>The account was changed by another request after it was read. Maps to 409.</summary>
public class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException()
        : base("The account was changed by another request. Try again.")
    {
    }
}
