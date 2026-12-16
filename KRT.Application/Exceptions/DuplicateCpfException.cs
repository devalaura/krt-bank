namespace KRT.Application.Exceptions;

public class DuplicateCpfException : Exception
{
    public DuplicateCpfException()
        : base("An account with this CPF already exists.")
    {
    }
}
