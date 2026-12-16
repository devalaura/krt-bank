using KRT.Domain.Accounts;
using KRT.Domain.Exceptions;

namespace KRT.Tests.Domain;

public class CpfTests
{
    [Theory]
    [InlineData("52998224725")]
    [InlineData("529.982.247-25")]
    public void Create_ValidCpf_StoresOnlyDigits(string input)
    {
        var cpf = Cpf.Create(input);

        Assert.Equal("52998224725", cpf.Value);
    }

    [Theory]
    [InlineData("529.982.247-35")] // wrong first check digit
    [InlineData("529.982.247-24")] // wrong second check digit
    [InlineData("111.111.111-11")]
    [InlineData("00000000000")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("5299822472")]
    [InlineData("529982247250")]
    [InlineData("5299822472A")]
    public void Create_InvalidCpf_ThrowsDomainException(string? input)
    {
        var exception = Assert.Throws<DomainException>(() => Cpf.Create(input));

        Assert.Equal("Invalid CPF.", exception.Message);
    }

    [Fact]
    public void Masked_ShowsOnlyMiddleDigits()
    {
        var cpf = Cpf.Create("529.982.247-25");

        Assert.Equal("***.982.247-**", cpf.Masked);
    }

    [Fact]
    public void ToString_ReturnsMaskedValue()
    {
        var cpf = Cpf.Create("529.982.247-25");

        Assert.Equal("***.982.247-**", cpf.ToString());
    }
}
