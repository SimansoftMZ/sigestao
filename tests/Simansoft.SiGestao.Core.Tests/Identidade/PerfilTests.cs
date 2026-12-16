using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

public class PerfilTests
{
    private const string MensagemNome = "O nome do perfil deve ter entre 1 e 100 caracteres, sem espaços no início nem no fim.";
    private const string MensagemReservado = "O nome «Administrador» está reservado ao perfil Administrador.";
    private const string MensagemAdministrador = "O perfil Administrador não se altera nem se apaga.";

    private static readonly CatalogoPermissoes Catalogo = new(PermissoesBase.Todas);

    public static TheoryData<string> NomesInvalidos =>
        ["", "  ", null!, new string('a', 101), " IT", "IT "];

    public static TheoryData<string> CodigosForaDoCatalogo =>
        ["Empresa.Alterar", "perfis.gerir", "Vendas.Emitir", "", null!];

    [Fact]
    public void Construtor_PermissoesDoCatalogo_CriaUmaLinhaPorCodigo()
    {
        var consulta = new Perfil("Consulta", [], Catalogo);
        var it = new Perfil("IT", ["Acessos.Gerir", "Utilizadores.RedefinirPalavraPasse"], Catalogo);
        var longo = new Perfil(new string('n', 100), [], Catalogo);

        Assert.Equal("Consulta", consulta.Nome);
        Assert.False(consulta.Administrador);
        Assert.Empty(consulta.Permissoes);
        Assert.Equal("IT", it.Nome);
        Assert.False(it.Administrador);
        Assert.All(it.Permissoes, p => Assert.Equal(it.Id, p.PerfilId));
        Assert.Equal(["Acessos.Gerir", "Utilizadores.RedefinirPalavraPasse"], it.Permissoes.Select(p => p.Permissao));
        Assert.Equal(new string('n', 100), longo.Nome);
    }

    [Theory]
    [MemberData(nameof(NomesInvalidos))]
    public void Construtor_NomeInvalido_LancaArgumentException(string nome)
    {
        var ex = Assert.Throws<ArgumentException>(() => new Perfil(nome, [], Catalogo));

        Assert.Equal("nome", ex.ParamName);
        Assert.StartsWith(MensagemNome, ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Administrador")]
    [InlineData("administrador")]
    [InlineData("ADMINISTRADOR")]
    public void Construtor_NomeReservado_LancaArgumentException(string nome)
    {
        var ex = Assert.Throws<ArgumentException>(() => new Perfil(nome, [], Catalogo));

        Assert.Equal("nome", ex.ParamName);
        Assert.StartsWith(MensagemReservado, ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Administrador")]
    [InlineData("administrador")]
    [InlineData("ADMINISTRADOR")]
    public void Nome_Reservado_LancaArgumentException(string nome)
    {
        var perfil = new Perfil("IT", [], Catalogo);

        var ex = Assert.Throws<ArgumentException>(() => perfil.Nome = nome);

        Assert.Equal("nome", ex.ParamName);
        Assert.StartsWith(MensagemReservado, ex.Message, StringComparison.Ordinal);
        Assert.Equal("IT", perfil.Nome);
    }

    [Theory]
    [MemberData(nameof(CodigosForaDoCatalogo))]
    public void Construtor_CodigoForaDoCatalogo_LancaArgumentException(string codigo)
    {
        var catalogo = new CatalogoPermissoes(PermissoesBase.Todas.Where(p => p.Codigo != "Empresa.Alterar"));

        var ex = Assert.Throws<ArgumentException>(() => new Perfil("IT", [codigo], catalogo));

        Assert.Equal("permissoes", ex.ParamName);
        Assert.StartsWith($"A permissão «{codigo}» não existe no catálogo.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Construtor_CodigoRepetido_LancaArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => new Perfil("IT", ["Perfis.Gerir", "Perfis.Gerir"], Catalogo));

        Assert.Equal("permissoes", ex.ParamName);
        Assert.StartsWith("A permissão «Perfis.Gerir» está repetida no perfil.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Construtor_ArgumentoNulo_LancaArgumentNullException()
    {
        var semPermissoes = Assert.Throws<ArgumentNullException>(() => new Perfil("IT", null!, Catalogo));
        var semCatalogo = Assert.Throws<ArgumentNullException>(() => new Perfil("IT", [], null!));

        Assert.Equal("permissoes", semPermissoes.ParamName);
        Assert.Equal("catalogo", semCatalogo.ParamName);
    }

    [Fact]
    public void CriarAdministrador_SemArgumentos_ChamaSeAdministradorSemLinhas()
    {
        var perfil = Perfil.CriarAdministrador();

        Assert.Equal("Administrador", perfil.Nome);
        Assert.True(perfil.Administrador);
        Assert.Empty(perfil.Permissoes);
    }

    [Fact]
    public void Nome_PerfilAdministrador_LancaInvalidOperationException()
    {
        var perfil = Perfil.CriarAdministrador();

        var ex = Assert.Throws<InvalidOperationException>(() => perfil.Nome = "Outro");

        Assert.Equal(MensagemAdministrador, ex.Message);
        Assert.Equal("Administrador", perfil.Nome);
    }

    [Fact]
    public void Nome_PerfilNormal_Altera()
    {
        var perfil = new Perfil("IT", [], Catalogo);

        perfil.Nome = "Outro";

        Assert.Equal("Outro", perfil.Nome);
    }

    [Fact]
    public void Nome_CaracterNulo_LancaArgumentException()
    {
        var perfil = new Perfil("IT", [], Catalogo);

        var noConstrutor = Assert.Throws<ArgumentException>(() => new Perfil("I\0T", [], Catalogo));
        var noSetter = Assert.Throws<ArgumentException>(() => perfil.Nome = "I\0T");

        Assert.Equal("nome", noConstrutor.ParamName);
        Assert.StartsWith(MensagemNome, noConstrutor.Message, StringComparison.Ordinal);
        Assert.Equal("nome", noSetter.ParamName);
        Assert.StartsWith(MensagemNome, noSetter.Message, StringComparison.Ordinal);
        Assert.Equal("IT", perfil.Nome);
    }

    [Fact]
    public void DefinirPermissoes_OutrosCodigos_SoMudaADiferenca()
    {
        var perfil = new Perfil("IT", ["Empresa.Alterar", "Perfis.Gerir"], Catalogo);
        var linhaQueFica = perfil.Permissoes.Single(p => p.Permissao == "Perfis.Gerir");

        perfil.DefinirPermissoes(["Perfis.Gerir", "Acessos.Gerir"], Catalogo);

        Assert.Equal(["Acessos.Gerir", "Perfis.Gerir"], perfil.Permissoes.Select(p => p.Permissao).Order(StringComparer.Ordinal));
        Assert.Same(linhaQueFica, perfil.Permissoes.Single(p => p.Permissao == "Perfis.Gerir"));
        Assert.All(perfil.Permissoes, p => Assert.Equal(perfil.Id, p.PerfilId));
    }

    [Theory]
    [InlineData(CodigoRecusado.ForaDoCatalogo)]
    [InlineData(CodigoRecusado.Repetido)]
    public void DefinirPermissoes_CodigoInvalido_LancaENaoMuda(CodigoRecusado caso)
    {
        var perfil = new Perfil("IT", ["Empresa.Alterar", "Perfis.Gerir"], Catalogo);
        var antes = perfil.Permissoes.ToList();
        string[] codigos = caso == CodigoRecusado.ForaDoCatalogo ? ["Acessos.Gerir", "Vendas.Emitir"] : ["Acessos.Gerir", "Acessos.Gerir"];
        var mensagem = caso == CodigoRecusado.ForaDoCatalogo
            ? "A permissão «Vendas.Emitir» não existe no catálogo."
            : "A permissão «Acessos.Gerir» está repetida no perfil.";

        var ex = Assert.Throws<ArgumentException>(() => perfil.DefinirPermissoes(codigos, Catalogo));

        Assert.Equal("permissoes", ex.ParamName);
        Assert.StartsWith(mensagem, ex.Message, StringComparison.Ordinal);
        Assert.Equal(antes, perfil.Permissoes);
    }

    [Fact]
    public void DefinirPermissoes_PerfilAdministrador_LancaInvalidOperationException()
    {
        var perfil = Perfil.CriarAdministrador();

        var ex = Assert.Throws<InvalidOperationException>(() => perfil.DefinirPermissoes(["Perfis.Gerir"], Catalogo));

        Assert.Equal(MensagemAdministrador, ex.Message);
        Assert.Empty(perfil.Permissoes);
    }

    public enum CodigoRecusado
    {
        ForaDoCatalogo,
        Repetido,
    }
}
