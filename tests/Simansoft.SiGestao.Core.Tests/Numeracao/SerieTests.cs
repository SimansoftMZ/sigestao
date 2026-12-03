using Simansoft.SiGestao.Core.Numeracao;

namespace Simansoft.SiGestao.Core.Tests.Numeracao;

public class SerieTests
{
    private static readonly DateOnly Data = new(2026, 6, 30);

    public static TheoryData<string> TiposInvalidos =>
        ["", "ft", "Ft", "FÁ", "F1", " FT", "ABCDEF", null!];

    public static TheoryData<string> CodigosInvalidos =>
        ["", "a", "Á", "A-1", " A", "ABCDEFGHIJK", null!];

    [Theory]
    [InlineData("FT", "A")]
    [InlineData("ABCDE", "ABCDEFGHIJ")]
    [InlineData("X", "2026")]
    [InlineData("NC", "A1")]
    public void Construtor_TipoECodigoValidos_GuardaValores(string tipo, string codigo)
    {
        var serie = new Serie(tipo, codigo);

        Assert.Equal(tipo, serie.TipoDocumento);
        Assert.Equal(codigo, serie.Codigo);
        Assert.Empty(serie.Contadores);
    }

    [Theory]
    [MemberData(nameof(TiposInvalidos))]
    public void Construtor_TipoInvalido_LancaArgumentException(string tipo)
    {
        var ex = Assert.Throws<ArgumentException>(() => new Serie(tipo, "A"));

        Assert.Equal("tipoDocumento", ex.ParamName);
        Assert.StartsWith("O tipo de documento deve ter de 1 a 5 letras maiúsculas (A–Z).", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(CodigosInvalidos))]
    public void Construtor_CodigoInvalido_LancaArgumentException(string codigo)
    {
        var ex = Assert.Throws<ArgumentException>(() => new Serie("FT", codigo));

        Assert.Equal("codigo", ex.ParamName);
        Assert.StartsWith("O código da série deve ter de 1 a 10 letras maiúsculas (A–Z) ou algarismos.", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Construtor_ContinuacaoComNumeroInferiorA1_LancaArgumentException(int numero)
    {
        var ex = Assert.Throws<ArgumentException>(() => new Serie("FT", "A", numero, Data));

        Assert.Equal("ultimoNumero", ex.ParamName);
        Assert.StartsWith("O último número do software anterior deve ser pelo menos 1.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Construtor_ContinuacaoSemData_LancaArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => new Serie("FT", "A", 1234, null));

        Assert.Equal("ultimaData", ex.ParamName);
        Assert.StartsWith("O último número e a última data do software anterior indicam-se juntos.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Construtor_ContinuacaoSemNumero_LancaArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => new Serie("FT", "A", null, Data));

        Assert.Equal("ultimoNumero", ex.ParamName);
        Assert.StartsWith("O último número e a última data do software anterior indicam-se juntos.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Construtor_ContinuacaoCompleta_CriaContadorDoAnoDaData()
    {
        var serie = new Serie("FT", "A", 1234, Data);

        var contador = Assert.Single(serie.Contadores);
        Assert.Equal(serie.Id, contador.SerieId);
        Assert.Equal(2026, contador.Ano);
        Assert.Equal(1234, contador.UltimoNumero);
        Assert.Equal(Data, contador.UltimaData);
    }
}
