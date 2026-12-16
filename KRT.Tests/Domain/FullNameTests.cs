using KRT.Domain.Accounts;
using KRT.Domain.Exceptions;

namespace KRT.Tests.Domain;

public class FullNameTests
{
    [Theory]
    [InlineData("Maria da Silva")]
    [InlineData("José D'Ávila")]
    [InlineData("Ana-Clara Souza")]
    [InlineData("Maria e Silva")]
    [InlineData("João Pedro e Souza")]
    public void Create_ValidName_KeepsValue(string input)
    {
        var name = FullName.Create(input);

        Assert.Equal(input, name.Value);
    }

    [Fact]
    public void Create_TypographicApostrophe_IsAcceptedAsPlainApostrophe()
    {
        var name = FullName.Create("José D’Ávila");

        Assert.Equal("José D'Ávila", name.Value);
    }

    [Fact]
    public void Create_ExtraSpaces_AreRemoved()
    {
        var name = FullName.Create("  Maria   da  Silva ");

        Assert.Equal("Maria da Silva", name.Value);
    }

    [Fact]
    public void Create_NameWithMaxLength_IsAccepted()
    {
        var input = "Maria " + new string('a', FullName.MaxLength - "Maria ".Length);

        Assert.Equal(FullName.MaxLength, FullName.Create(input).Value.Length);
    }

    [Fact]
    public void Create_NameLongerThanMaxLength_ThrowsDomainException()
    {
        var input = "Maria " + new string('a', FullName.MaxLength - "Maria ".Length + 1);

        var exception = Assert.Throws<DomainException>(() => FullName.Create(input));

        Assert.Equal("Full name must have at most 200 characters.", exception.Message);
    }

    [Fact]
    public void Create_ExtraSpacesDoNotCountTowardMaxLength()
    {
        var input = "Maria   " + new string('a', FullName.MaxLength - "Maria ".Length);

        Assert.Equal(FullName.MaxLength, FullName.Create(input).Value.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Maria")]
    [InlineData("Maria S")]
    [InlineData("M Silva")]
    [InlineData("Maria e")]
    [InlineData("Maria - Silva")]
    [InlineData("Maria ' Silva")]
    [InlineData("Maria Silva2")]
    [InlineData("Maria --")]
    [InlineData("A-B Silva")]
    [InlineData("-Maria Silva")]
    [InlineData("Maria- Silva")]
    [InlineData("Ana--Clara Souza")]
    [InlineData("'Maria Silva")]
    [InlineData("Maria D'' Silva")]
    public void Create_InvalidName_ThrowsDomainException(string? input)
    {
        var exception = Assert.Throws<DomainException>(() => FullName.Create(input));

        Assert.Equal("Full name must contain at least a first name and a last name.", exception.Message);
    }
}
