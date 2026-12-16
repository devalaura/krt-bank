using KRT.Domain.Exceptions;

namespace KRT.Domain.Accounts;

public sealed record Cpf
{
    private const int Length = 11;
    private const int CheckDigitModulus = 11;

    private Cpf(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public string Masked => $"***.{Value.Substring(3, 3)}.{Value.Substring(6, 3)}-**";

    public static Cpf Create(string? value)
    {
        var digits = value?.Replace(".", "").Replace("-", "") ?? "";

        if (!IsValid(digits))
        {
            throw new DomainException("Invalid CPF.");
        }

        return new Cpf(digits);
    }

    public override string ToString() => Masked;

    private static bool IsValid(string digits)
    {
        return digits.Length == Length
            && digits.All(char.IsAsciiDigit)
            && digits.Distinct().Count() > 1
            && HasValidCheckDigit(digits, 9)
            && HasValidCheckDigit(digits, 10);
    }

    private static bool HasValidCheckDigit(string digits, int position)
    {
        var sum = 0;

        for (var i = 0; i < position; i++)
        {
            sum += (digits[i] - '0') * (position + 1 - i);
        }

        var remainder = sum % CheckDigitModulus;
        var expected = remainder < 2 ? 0 : CheckDigitModulus - remainder;

        return digits[position] - '0' == expected;
    }
}
