using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.Core.Tests.Empresas;

public class EmpresaTests
{
    [Fact]
    public void Construtor_DadosValidos_GuardaValoresComIdVersao7()
    {
        var empresa = new Empresa("Ferragens da Matola, Lda", "MZ", "400000001");

        Assert.Equal("Ferragens da Matola, Lda", empresa.Nome);
        Assert.Equal("MZ", empresa.Pais);
        Assert.Equal("400000001", empresa.NumeroFiscal);
        Assert.Equal(7, empresa.Id.Version);
    }

    [Theory]
    [InlineData("", "MZ", "400000001")]
    [InlineData("  ", "MZ", "400000001")]
    [InlineData("N", "mz", "400000001")]
    [InlineData("N", "MOZ", "400000001")]
    [InlineData("N", "M1", "400000001")]
    [InlineData("N", "MZ", "000000000")]
    public void Construtor_DadoInvalido_LancaArgumentException(string nome, string pais, string numeroFiscal)
    {
        Assert.ThrowsAny<ArgumentException>(() => new Empresa(nome, pais, numeroFiscal));
    }

    [Fact]
    public void Construtor_NomeCom201Caracteres_LancaArgumentException()
    {
        Assert.ThrowsAny<ArgumentException>(() => new Empresa(new string('a', 201), "MZ", "400000001"));
    }

    [Fact]
    public void Construtor_NumeroFiscalNulo_LancaArgumentException()
    {
        var ex = Record.Exception(() => new Empresa("Empresa", "MZ", null!));

        Assert.IsAssignableFrom<ArgumentException>(ex);
    }

    [Fact]
    public void Construtor_OutroPaisMinusculas_GuardaEmMaiusculas()
    {
        var empresa = new Empresa("Empresa", "PT", "ab12");

        Assert.Equal("AB12", empresa.NumeroFiscal);
    }

    [Fact]
    public void Nome_ValorInvalido_LancaArgumentExceptionEMantemNome()
    {
        var empresa = new Empresa("Ferragens da Matola, Lda", "MZ", "400000001");

        Assert.ThrowsAny<ArgumentException>(() => empresa.Nome = "");

        Assert.Equal("Ferragens da Matola, Lda", empresa.Nome);
    }
}
