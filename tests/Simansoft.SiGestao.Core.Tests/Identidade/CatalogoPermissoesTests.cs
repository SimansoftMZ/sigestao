using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Core.Tests.Identidade;

public class CatalogoPermissoesTests
{
    private static readonly Permissao Emitir = new("Vendas.Emitir", "Emitir vendas");
    private static readonly Permissao Anular = new("Vendas.Anular", "Anular vendas");

    public static TheoryData<string> CodigosNaoRegistados =>
        ["Vendas.Anular", "Vendas.EMITIR", "", null!];

    public static TheoryData<Permissao, Permissao> Repetidas =>
        new()
        {
            { Emitir, new Permissao("Vendas.Emitir", "Emitir vendas") },
            { Emitir, new Permissao("Vendas.Emitir", "Outra descrição") },
            { Emitir, new Permissao("Vendas.EMITIR", "Emitir vendas") },
        };

    [Fact]
    public void Construtor_CodigosDistintos_TodasPelaOrdemRecebida()
    {
        var catalogo = new CatalogoPermissoes([Emitir, Anular]);

        Assert.Equal([Emitir, Anular], catalogo.Todas);
    }

    [Theory]
    [MemberData(nameof(Repetidas))]
    public void Construtor_CodigoRepetido_LancaArgumentException(Permissao primeira, Permissao segunda)
    {
        var ex = Assert.Throws<ArgumentException>(() => new CatalogoPermissoes([primeira, segunda]));

        Assert.Equal("permissoes", ex.ParamName);
        Assert.StartsWith($"A permissão «{segunda.Codigo}» está registada mais de uma vez.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Construtor_ElementoNulo_LancaArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => new CatalogoPermissoes([Emitir, null!]));

        Assert.Equal("permissoes", ex.ParamName);
        Assert.StartsWith("A lista de permissões tem um elemento nulo.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Contem_CodigoRegistado_Verdadeiro()
    {
        var catalogo = new CatalogoPermissoes([Emitir]);

        Assert.True(catalogo.Contem("Vendas.Emitir"));
    }

    [Theory]
    [MemberData(nameof(CodigosNaoRegistados))]
    public void Contem_CodigoNaoRegistado_Falso(string? codigo)
    {
        var catalogo = new CatalogoPermissoes([Emitir]);

        Assert.False(catalogo.Contem(codigo));
    }

    [Fact]
    public void AddPermissoes_SemPermissoes_CatalogoComAsQuatroDaBase()
    {
        using var fornecedor = new ServiceCollection().AddPermissoes().BuildServiceProvider();

        var catalogo = fornecedor.GetRequiredService<CatalogoPermissoes>();

        Assert.Equal(
            [
                ("Empresa.Alterar", "Alterar o nome e o fuso da empresa"),
                ("Perfis.Gerir", "Criar, alterar e apagar perfis"),
                ("Acessos.Gerir", "Dar, alterar e retirar acessos"),
                ("Utilizadores.RedefinirPalavraPasse", "Redefinir a palavra-passe de um utilizador"),
            ],
            catalogo.Todas.Select(p => (p.Codigo, p.Descricao)));
    }

    [Fact]
    public void AddPermissoes_DoisModulos_JuntaBaseEOsDois()
    {
        var stocks = new Permissao("Stocks.Mover", "Mover stocks");
        var servicos = new ServiceCollection()
            .AddPermissoes(Emitir)
            .AddPermissoes(stocks);
        using var fornecedor = servicos.BuildServiceProvider();

        var catalogo = fornecedor.GetRequiredService<CatalogoPermissoes>();

        Assert.Equal(6, catalogo.Todas.Count);
        Assert.Equal(
            ["Empresa.Alterar", "Perfis.Gerir", "Acessos.Gerir", "Utilizadores.RedefinirPalavraPasse", "Vendas.Emitir", "Stocks.Mover"],
            catalogo.Todas.Select(p => p.Codigo));
        Assert.Same(catalogo, fornecedor.GetRequiredService<CatalogoPermissoes>());
    }

    [Fact]
    public void AddPermissoes_PermissaoRegistadaPorFabrica_NaoLancaEJuntaNoCatalogo()
    {
        var servicos = new ServiceCollection();
        servicos.AddSingleton(_ => new Permissao("Stocks.Mover", "Mover stock"));

        servicos.AddPermissoes(Emitir);
        using var fornecedor = servicos.BuildServiceProvider();

        var catalogo = fornecedor.GetRequiredService<CatalogoPermissoes>();
        Assert.Equal(
            ["Empresa.Alterar", "Perfis.Gerir", "Acessos.Gerir", "Utilizadores.RedefinirPalavraPasse", "Stocks.Mover", "Vendas.Emitir"],
            catalogo.Todas.Select(p => p.Codigo));
    }

    [Fact]
    public void AddPermissoes_CatalogoJaRegistado_SubstituiPeloDaBaseEDosModulos()
    {
        var servicos = new ServiceCollection();
        servicos.AddSingleton(new CatalogoPermissoes([]));

        servicos.AddPermissoes(Emitir);
        using var fornecedor = servicos.BuildServiceProvider();

        var catalogo = Assert.Single(fornecedor.GetServices<CatalogoPermissoes>());
        Assert.Equal(
            ["Empresa.Alterar", "Perfis.Gerir", "Acessos.Gerir", "Utilizadores.RedefinirPalavraPasse", "Vendas.Emitir"],
            catalogo.Todas.Select(p => p.Codigo));
    }

    [Fact]
    public void Todas_NaoExpoeOArrayInterno()
    {
        var catalogo = new CatalogoPermissoes([Emitir, Anular]);

        Assert.Throws<NotSupportedException>(() => ((IList<Permissao>)catalogo.Todas)[0] = Anular);
    }

    [Fact]
    public void AddPermissoes_CodigoJaRegistado_LancaArgumentExceptionNoRegisto()
    {
        var servicos = new ServiceCollection().AddPermissoes(Emitir);

        var ex = Assert.Throws<ArgumentException>(() => servicos.AddPermissoes(Emitir));

        Assert.StartsWith("A permissão «Vendas.Emitir» está registada mais de uma vez.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddPermissoes_CodigoDaBase_LancaArgumentException()
    {
        var servicos = new ServiceCollection();

        var ex = Assert.Throws<ArgumentException>(() => servicos.AddPermissoes(new Permissao("Empresa.Alterar", "Outra")));

        Assert.StartsWith("A permissão «Empresa.Alterar» está registada mais de uma vez.", ex.Message, StringComparison.Ordinal);
    }
}
