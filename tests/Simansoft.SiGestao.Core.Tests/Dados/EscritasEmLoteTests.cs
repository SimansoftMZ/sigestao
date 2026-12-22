using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Dados;

public class EscritasEmLoteTests(ContentoresSgbd contentores)
{
    private const string FormaDesconhecida = "Forma não reconhecida de actualização em lote; recusada.";

    private const string RecusaAuditada = "Numa entidade auditada, em lote só se actualiza a Versao; leia as linhas e grave pelo SaveChanges.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<BaseTeste> PrepararAsync(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await GravarForaAsync(bd, bd.A, 1);
        await GravarForaAsync(bd, bd.B, 2);
        return bd;
    }

    private static async Task GravarForaAsync(BaseTeste bd, Guid empresa, int quantidade)
    {
        await using var contexto = bd.Abrir(empresa);
        contexto.AddRange(Enumerable.Range(0, quantidade).Select(_ => new RegistoFora()));
        await contexto.SaveChangesAsync(Ct);
    }

    private static async Task<List<RegistoFora>> LerForaAsync(BaseTeste bd)
    {
        await using var contexto = bd.Abrir(null);
        return await contexto.Set<RegistoFora>().IgnoreQueryFilters().AsNoTracking().ToListAsync(Ct);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecuteDelete_ComEmpresaActiva_SoApagaDessaEmpresa(string sgbd)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);

        await contexto.Set<RegistoFora>().ExecuteDeleteAsync(Ct);

        var restantes = await LerForaAsync(bd);
        Assert.Equal(2, restantes.Count);
        Assert.All(restantes, r => Assert.Equal(bd.B, r.EmpresaId));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecuteUpdate_OutraPropriedade_SoActualizaEmpresaActiva(string sgbd)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);

        await contexto.Set<RegistoFora>().Where(r => r.Descricao == "teste").ExecuteUpdateAsync(
            s => s.SetProperty(r => r.Descricao, "mudada").SetProperty(r => r.Versao, r => r.Versao + 1), Ct);

        var todos = await LerForaAsync(bd);
        var deA = Assert.Single(todos, r => r.EmpresaId == bd.A);
        Assert.Equal("mudada", deA.Descricao);
        Assert.Equal(2, deA.Versao);
        Assert.All(todos.Where(r => r.EmpresaId == bd.B), r =>
        {
            Assert.Equal("teste", r.Descricao);
            Assert.Equal(1, r.Versao);
        });
    }

    public static IEnumerable<TheoryDataRow<string, bool>> AtribuiEmpresaId =>
        Sgbds.Todos.SelectMany(t => Booleanos.Select(porNome => new TheoryDataRow<string, bool>(t.Data, porNome)
        {
            Traits = t.Traits,
        }));

    [Theory]
    [MemberData(nameof(AtribuiEmpresaId))]
    public async Task ExecuteUpdate_AtribuiEmpresaId_Lanca(string sgbd, bool porNome)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var destino = bd.B;

        await Assert.ThrowsAsync<InvalidOperationException>(() => porNome
            ? contexto.Set<RegistoFora>().ExecuteUpdateAsync(
                s => s.SetProperty(r => EF.Property<Guid>(r, "EmpresaId"), destino), Ct)
            : contexto.Set<RegistoFora>().ExecuteUpdateAsync(s => s.SetProperty(r => r.EmpresaId, destino), Ct));

        Assert.Equal(1, (await LerForaAsync(bd)).Count(r => r.EmpresaId == bd.A));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecuteUpdate_SeletorNaoReconhecido_Lanca(string sgbd)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            contexto.Set<RegistoFora>().ExecuteUpdateAsync(
                s => s.SetProperty(r => EF.Property<string>(r, "Descricao"), "mudada"), Ct));

        Assert.All(await LerForaAsync(bd), r => Assert.Equal("teste", r.Descricao));
    }

    private sealed class Projeccao
    {
        public Guid Id { get; set; }

        public Guid Empresa { get; set; }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecuteUpdate_SobreProjeccao_Lanca(string sgbd)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var destino = bd.B;

        var anonima = await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.Set<RegistoFora>()
            .Select(r => new { r.Id, Empresa = r.EmpresaId })
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Empresa, destino), Ct));
        var nomeada = await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.Set<RegistoFora>()
            .Select(r => new Projeccao { Id = r.Id, Empresa = r.EmpresaId })
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Empresa, destino), Ct));

        // Só o tipo da excepção não chega: a regra das auditadas também recusa uma projecção.
        Assert.Equal(FormaDesconhecida, anonima.Message);
        Assert.Equal(FormaDesconhecida, nomeada.Message);
        Assert.Equal(1, (await LerForaAsync(bd)).Count(r => r.EmpresaId == bd.A));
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
            ? contexto.Set<RegistoFora>().IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa])
            : contexto.Set<RegistoFora>().IgnoreQueryFilters();

        await Assert.ThrowsAsync<InvalidOperationException>(() => apagar
            ? consulta.ExecuteDeleteAsync(Ct)
            : consulta.ExecuteUpdateAsync(s => s.SetProperty(r => r.Descricao, "mudada"), Ct));

        var todos = await LerForaAsync(bd);
        Assert.Equal(3, todos.Count);
        Assert.All(todos, r => Assert.Equal("teste", r.Descricao));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecuteUpdate_ValorComSubqueryIgnorandoFiltro_Lanca(string sgbd)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            contexto.Set<RegistoFora>().ExecuteUpdateAsync(
                s => s.SetProperty(
                    r => r.Descricao,
                    r => contexto.Set<RegistoFora>().IgnoreQueryFilters(new[] { ModeloExtensions.FiltroEmpresa })
                        .Max(x => x.Descricao)!),
                Ct));

        Assert.All(await LerForaAsync(bd), r => Assert.Equal("teste", r.Descricao));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EscritaEmLote_Auditada_LinhasIntactas(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await bd.GravarAsync(bd.A, 1);
        await using var contexto = bd.Abrir(bd.A);

        var alterar = await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.Set<RegistoTeste>()
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Descricao, "mudada"), Ct));
        var apagar = await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.Set<RegistoTeste>().ExecuteDeleteAsync(Ct));

        Assert.Equal(RecusaAuditada, alterar.Message);
        Assert.Equal(RecusaAuditada, apagar.Message);
        var intacto = Assert.Single(await bd.LerTodosAsync());
        Assert.Equal("teste", intacto.Descricao);
        Assert.Equal(1, intacto.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecuteUpdate_SoVersaoAuditada_SoActualizaEmpresaActiva(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await bd.GravarAsync(bd.A, 1);
        await bd.GravarAsync(bd.B, 1);
        await using var contexto = bd.Abrir(bd.A);

        await contexto.Set<RegistoTeste>().ExecuteUpdateAsync(s => s.SetProperty(r => r.Versao, r => r.Versao + 1), Ct);

        var todos = await bd.LerTodosAsync();
        Assert.Equal(2, Assert.Single(todos, r => r.EmpresaId == bd.A).Versao);
        Assert.Equal(1, Assert.Single(todos, r => r.EmpresaId == bd.B).Versao);
    }
}
