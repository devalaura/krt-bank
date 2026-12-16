using KRT.Domain.Exceptions;

namespace KRT.Domain.Accounts;

public sealed record FullName
{
    private FullName(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static FullName Create(string? value)
    {
        // Composes accented letters sent as letter + combining mark.
        var words = (value ?? "").Normalize().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        if (words.Length < 2 || !words.All(IsValidWord))
        {
            throw new DomainException("Full name must contain at least a first name and a last name.");
        }

        return new FullName(string.Join(' ', words));
    }

    public override string ToString() => Value;

    private static bool IsValidWord(string word)
    {
        return word.All(c => char.IsLetter(c) || c is '-' or '\'')
            && word.Count(char.IsLetter) >= 2;
    }
}
