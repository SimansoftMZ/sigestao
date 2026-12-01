using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Dados;

public class EscritasEmLoteTests(ContentoresSgbd contentores)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<BaseTeste> PrepararAsync(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await bd.GravarAsync(bd.A, 1);
        await bd.GravarAsync(bd.B, 2);
        return bd;
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecuteDelete_ComEmpresaActiva_SoApagaDessaEmpresa(string sgbd)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);

        await contexto.Set<RegistoTeste>().ExecuteDeleteAsync(Ct);

        var restantes = await bd.LerTodosAsync();
        Assert.Equal(2, restantes.Count);
        Assert.All(restantes, r => Assert.Equal(bd.B, r.EmpresaId));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecuteUpdate_OutraPropriedade_SoActualizaEmpresaActiva(string sgbd)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);

        await contexto.Set<RegistoTeste>().ExecuteUpdateAsync(
            s => s.SetProperty(r => r.Descricao, "mudada").SetProperty(r => r.Versao, r => r.Versao + 1), Ct);

        var todos = await bd.LerTodosAsync();
        var deA = Assert.Single(todos, r => r.EmpresaId == bd.A);
        Assert.Equal("mudada", deA.Descricao);
        Assert.Equal(2, deA.Versao);
        Assert.All(todos.Where(r => r.EmpresaId == bd.B), r =>
        {
            Assert.Equal("teste", r.Descricao);
            Assert.Equal(1, r.Versao);
        });
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecuteUpdate_AtribuiEmpresaId_Lanca(string sgbd)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var destino = bd.B;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            contexto.Set<RegistoTeste>().ExecuteUpdateAsync(s => s.SetProperty(r => r.EmpresaId, destino), Ct));

        Assert.Equal(1, (await bd.LerTodosAsync()).Count(r => r.EmpresaId == bd.A));
    }

    private static readonly bool[] Booleanos = [false, true];

    public static IEnumerable<TheoryDataRow<string, bool, bool>> IgnorarFiltro =>
        Sgbds.Todos.SelectMany(t => Booleanos.SelectMany(apagar =>
            Booleanos.Select(porNome => new TheoryDataRow<string, bool, bool>(t.Data, apagar, porNome)
            {
                Traits = t.Traits,
            })));

    [Theory]
    [MemberData(nameof(IgnorarFiltro))]
    public async Task EscritaEmLote_IgnorandoFiltroEmpresa_Lanca(string sgbd, bool apagar, bool porNome)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var consulta = porNome
            ? contexto.Set<RegistoTeste>().IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa])
            : contexto.Set<RegistoTeste>().IgnoreQueryFilters();

        await Assert.ThrowsAsync<InvalidOperationException>(() => apagar
            ? consulta.ExecuteDeleteAsync(Ct)
            : consulta.ExecuteUpdateAsync(s => s.SetProperty(r => r.Descricao, "mudada"), Ct));

        var todos = await bd.LerTodosAsync();
        Assert.Equal(3, todos.Count);
        Assert.All(todos, r => Assert.Equal("teste", r.Descricao));
    }
}
