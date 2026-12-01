namespace Simansoft.SiGestao.Core.Tests;

public class NumeroFiscalTests
{
    [Fact]
    public void EValido_MzNoveAlgarismos_Verdadeiro()
    {
        Assert.True(NumeroFiscal.EValido("MZ", "400000001"));
    }

    [Theory]
    [InlineData("000000000")]
    [InlineData("40000000A")]
    [InlineData("40000000")]
    [InlineData("4000000012")]
    [InlineData("")]
    [InlineData("٤٠٠٠٠٠٠٠١")]
    public void EValido_MzInvalido_Falso(string numero)
    {
        Assert.False(NumeroFiscal.EValido("MZ", numero));
    }

    [Theory]
    [InlineData("PT", "1")]
    [InlineData("PT", "12345678901234567890")]
    public void EValido_OutroPaisAte20Caracteres_Verdadeiro(string pais, string numero)
    {
        Assert.True(NumeroFiscal.EValido(pais, numero));
    }

    [Theory]
    [InlineData("PT", "")]
    [InlineData("PT", "   ")]
    [InlineData("PT", "123456789012345678901")]
    public void EValido_OutroPaisInvalido_Falso(string pais, string numero)
    {
        Assert.False(NumeroFiscal.EValido(pais, numero));
    }
}
