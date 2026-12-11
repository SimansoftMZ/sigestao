using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

public class PermissaoTests
{
    private const string MensagemCodigo = "O código da permissão deve ter a forma Area.Accao: dois segmentos de letras (A–Z, a–z), cada um começado por maiúscula, separados por um ponto, até 100 caracteres.";

    private static readonly string CodigoDe100 = "A" + new string('a', 48) + "." + "B" + new string('b', 49);

    public static TheoryData<string> CodigosValidos =>
        ["Empresa.Alterar", "Utilizadores.RedefinirPalavraPasse", "A.B", "Saft.ExportarXML", CodigoDe100];

    public static TheoryData<string> CodigosInvalidos =>
    [
        "",
        "Empresa",
        "Empresa.",
        ".Alterar",
        "Empresa..Alterar",
        "Empresa.Alterar.Tudo",
        "empresa.Alterar",
        "Empresa.alterar",
        "Empresa1.Alterar",
        "Empresa.Alterar2",
        "Município.Alterar",
        "Empresa_X.Alterar",
        "Empresa-X.Alterar",
        " Empresa.Alterar",
        "Empresa.Alterar ",
        CodigoDe100 + "b",
        null!,
    ];

    [Theory]
    [MemberData(nameof(CodigosValidos))]
    public void Construtor_CodigoValido_GuardaCodigoEDescricao(string codigo)
    {
        var permissao = new Permissao(codigo, "Descrição");

        Assert.Equal(codigo, permissao.Codigo);
        Assert.Equal("Descrição", permissao.Descricao);
    }

    [Theory]
    [MemberData(nameof(CodigosInvalidos))]
    public void Construtor_CodigoInvalido_LancaArgumentException(string codigo)
    {
        var ex = Assert.Throws<ArgumentException>(() => new Permissao(codigo, "Descrição"));

        Assert.Equal("codigo", ex.ParamName);
        Assert.StartsWith(MensagemCodigo, ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Construtor_DescricaoVazia_LancaArgumentException(string? descricao)
    {
        var ex = Assert.Throws<ArgumentException>(() => new Permissao("Empresa.Alterar", descricao!));

        Assert.Equal("descricao", ex.ParamName);
        Assert.StartsWith("A descrição da permissão é obrigatória.", ex.Message, StringComparison.Ordinal);
    }
}
