using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Dados;

public class VersaoTests(ContentoresSgbd contentores)
{
    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_Insercao_VersaoUm(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var registo = new RegistoTeste();
        contexto.Add(registo);

        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, registo.Versao);
    }

    public static IEnumerable<TheoryDataRow<string, bool>> TodosSincronoOuAssincrono =>
        Sgbds.Com(false, true);

    [Theory]
    [MemberData(nameof(TodosSincronoOuAssincrono))]
    public async Task SaveChanges_DuasAlteracoes_VersaoTres(string sgbd, bool assincrono)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var registo = new RegistoTeste();
        contexto.Add(registo);
        await Gravar(contexto, assincrono);

        registo.Descricao = "um";
        await Gravar(contexto, assincrono);
        registo.Descricao = "dois";
        await Gravar(contexto, assincrono);

        Assert.Equal(3, registo.Versao);
        Assert.Equal(3, Assert.Single(await bd.LerTodosAsync()).Versao);
    }

    private static async Task Gravar(DbContext contexto, bool assincrono)
    {
        if (assincrono)
        {
            await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        else
        {
            contexto.SaveChanges();
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_AlteracaoEmSimultaneo_LancaDbUpdateConcurrencyException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await bd.GravarAsync(bd.A, 1);
        await using var primeiro = bd.Abrir(bd.A);
        await using var segundo = bd.Abrir(bd.A);
        var registo1 = await primeiro.Set<RegistoTeste>().SingleAsync(TestContext.Current.CancellationToken);
        var registo2 = await segundo.Set<RegistoTeste>().SingleAsync(TestContext.Current.CancellationToken);
        registo1.Descricao = "primeiro";
        registo2.Descricao = "segundo";
        await primeiro.SaveChangesAsync(TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => segundo.SaveChangesAsync(TestContext.Current.CancellationToken));
    }
}
