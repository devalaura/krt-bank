using KRT.Domain.Exceptions;

namespace KRT.Domain.Accounts;

public sealed record FullName
{
    public const int MaxLength = 200;

    private FullName(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static FullName Create(string? value)
    {
        // Composes accented letters sent as letter + combining mark, and turns the
        // typographic apostrophe (U+2019) that phone keyboards send into a plain one.
        var words = (value ?? "")
            .Normalize()
            .Replace('’', '\'')
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        if (words.Length < 2
            || !IsValidWord(words[0])
            || !IsValidWord(words[^1])
            || !words[1..^1].All(word => IsValidWord(word) || IsSingleLetter(word)))
        {
            throw new DomainException("Full name must contain at least a first name and a last name.");
        }

        var name = string.Join(' ', words);

        if (name.Length > MaxLength)
        {
            throw new DomainException($"Full name must have at most {MaxLength} characters.");
        }

        return new FullName(name);
    }

    public override string ToString() => Value;

    // A middle word may be a single letter, such as the connector in "Maria e Silva".
    private static bool IsSingleLetter(string word) => word.Length == 1 && char.IsLetter(word[0]);

    // Each hyphen-separated part needs two letters or more ("Ana-Clara", not "A-B").
    // An apostrophe may follow a one-letter prefix ("D'Ávila"), but no part may
    // start or end with a separator or have two in a row.
    private static bool IsValidWord(string word)
    {
        return word.Split('-').All(IsValidPart);
    }

    private static bool IsValidPart(string part)
    {
        var segments = part.Split('\'');

        return segments.All(segment => segment.Length > 0 && segment.All(char.IsLetter))
            && part.Count(char.IsLetter) >= 2;
    }
}
