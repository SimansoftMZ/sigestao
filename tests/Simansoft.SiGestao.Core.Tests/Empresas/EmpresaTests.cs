using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Testing;

namespace Simansoft.SiGestao.Core.Tests.Empresas;

public class EmpresaTests
{
    [Fact]
    public void Construtor_DadosValidos_GuardaValoresComIdVersao7()
    {
        var empresa = new Empresa("Ferragens da Matola, Lda", "MZ", "400000001", "Africa/Maputo");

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
        Assert.ThrowsAny<ArgumentException>(() => new Empresa(nome, pais, numeroFiscal, "Africa/Maputo"));
    }

    [Fact]
    public void Construtor_NomeCom201Caracteres_LancaArgumentException()
    {
        Assert.ThrowsAny<ArgumentException>(() => new Empresa(new string('a', 201), "MZ", "400000001", "Africa/Maputo"));
    }

    [Fact]
    public void Construtor_NumeroFiscalNulo_LancaArgumentException()
    {
        var ex = Record.Exception(() => new Empresa("Empresa", "MZ", null!, "Africa/Maputo"));

        Assert.IsAssignableFrom<ArgumentException>(ex);
    }

    [Fact]
    public void Construtor_OutroPaisMinusculas_GuardaEmMaiusculas()
    {
        var empresa = new Empresa("Empresa", "PT", "ab12", "Africa/Maputo");

        Assert.Equal("AB12", empresa.NumeroFiscal);
    }

    [Fact]
    public void Nome_ValorInvalido_LancaArgumentExceptionEMantemNome()
    {
        var empresa = new Empresa("Ferragens da Matola, Lda", "MZ", "400000001", "Africa/Maputo");

        Assert.ThrowsAny<ArgumentException>(() => empresa.Nome = "");

        Assert.Equal("Ferragens da Matola, Lda", empresa.Nome);
    }

    [Fact]
    public void Nome_CaracterNulo_LancaArgumentException()
    {
        var empresa = new Empresa("Ferragens da Matola, Lda", "MZ", "400000001", "Africa/Maputo");

        var construtor = Assert.Throws<ArgumentException>(() => new Empresa("Empresa\0", "MZ", "400000001", "Africa/Maputo"));
        var setter = Assert.Throws<ArgumentException>(() => empresa.Nome = "Empresa\0");

        Assert.StartsWith("O nome deve ter entre 1 e 200 caracteres.", construtor.Message, StringComparison.Ordinal);
        Assert.StartsWith("O nome deve ter entre 1 e 200 caracteres.", setter.Message, StringComparison.Ordinal);
        Assert.Equal("Ferragens da Matola, Lda", empresa.Nome);
    }

    public static TheoryData<string> FusosInvalidos => ["Africa/Xpto", "", "  ", new string('A', 51)];

    [Fact]
    public void Construtor_FusoValido_GuardaFuso()
    {
        var empresa = new Empresa("Empresa", "MZ", "400000001", "Africa/Maputo");

        Assert.Equal("Africa/Maputo", empresa.Fuso);
    }

    [Theory]
    [MemberData(nameof(FusosInvalidos))]
    public void Construtor_FusoInvalido_LancaArgumentException(string fuso)
    {
        var ex = Assert.ThrowsAny<ArgumentException>(() => new Empresa("Empresa", "MZ", "400000001", fuso));

        Assert.Equal("fuso", ex.ParamName);
    }

    [Fact]
    public void Fuso_ValorValido_AlteraFuso()
    {
        var empresa = new Empresa("Empresa", "MZ", "400000001", "Africa/Maputo");

        empresa.Fuso = "Europe/Lisbon";

        Assert.Equal("Europe/Lisbon", empresa.Fuso);
    }

    [Theory]
    [MemberData(nameof(FusosInvalidos))]
    public void Fuso_ValorInvalido_LancaArgumentExceptionEMantemFuso(string fuso)
    {
        var empresa = new Empresa("Empresa", "MZ", "400000001", "Africa/Maputo");

        var ex = Assert.ThrowsAny<ArgumentException>(() => empresa.Fuso = fuso);

        Assert.Equal("fuso", ex.ParamName);
        Assert.Equal("Africa/Maputo", empresa.Fuso);
    }

    [Fact]
    public void Hoje_2230UtcDe31Dez2026EmMaputo_Devolve1Jan2027()
    {
        var empresa = new Empresa("Empresa", "MZ", "400000001", "Africa/Maputo");
        var relogio = new RelogioFixo(new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero));

        Assert.Equal(new DateOnly(2027, 1, 1), empresa.Hoje(relogio));
    }

    [Fact]
    public void Hoje_RelogioNulo_LancaArgumentNullException()
    {
        var empresa = new Empresa("Empresa", "MZ", "400000001", "Africa/Maputo");

        var ex = Assert.Throws<ArgumentNullException>(() => empresa.Hoje(null!));

        Assert.Equal("relogio", ex.ParamName);
    }
}
