using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Numeracao;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Numeracao;

public class SeriePersistenciaTests(ContentoresSgbd contentores)
{
    public enum Historico
    {
        SerieAlterada,
        SerieEliminada,
        ContadorEliminado,
    }

    private static readonly DateOnly Data = new(2026, 6, 30);

    internal static async Task<List<Serie>> LerSeriesAsync(BaseTeste bd, Guid? empresa)
    {
        await using var contexto = bd.Abrir(empresa);
        return await contexto.Set<Serie>().IgnoreQueryFilters().AsNoTracking()
            .Where(s => empresa == null || s.EmpresaId == empresa)
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    internal static async Task<List<ContadorSerie>> LerContadoresAsync(BaseTeste bd)
    {
        await using var contexto = bd.Abrir(null);
        return await contexto.Set<ContadorSerie>().IgnoreQueryFilters().AsNoTracking()
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    internal static async Task<Serie> GravarSerieAsync(BaseTeste bd, Guid empresa, string tipo = "FT", string codigo = "A", int? numero = null, DateOnly? data = null)
    {
        var serie = new Serie(tipo, codigo, numero, data);
        await using var contexto = bd.Abrir(empresa);
        contexto.Add(serie);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return serie;
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_SerieNova_GravaNaEmpresaActivaEInvisivelNaOutra(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await GravarSerieAsync(bd, bd.A);
        var ct = TestContext.Current.CancellationToken;

        await using var emA = bd.Abrir(bd.A);
        await using var emB = bd.Abrir(bd.B);
        var deA = await emA.Set<Serie>().AsNoTracking().SingleAsync(ct);

        Assert.Equal(bd.A, deA.EmpresaId);
        Assert.Equal(1, deA.Versao);
        Assert.Empty(await emB.Set<Serie>().AsNoTracking().ToListAsync(ct));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_TipoECodigoRepetidosNaEmpresa_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await GravarSerieAsync(bd, bd.A);
        await using var contexto = bd.Abrir(bd.A);
        contexto.Add(new Serie("FT", "A"));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Single(await LerSeriesAsync(bd, null));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_TipoECodigoDeOutraEmpresa_Grava(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await GravarSerieAsync(bd, bd.A);
        await GravarSerieAsync(bd, bd.B);

        var series = await LerSeriesAsync(bd, null);

        Assert.Equal(2, series.Count);
        Assert.Equal(new[] { bd.A, bd.B }.Order(), series.Select(s => s.EmpresaId).Order());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_SerieComContinuacao_GravaContadorNoMesmoSaveChanges(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A, numero: 1234, data: Data);

        var contador = Assert.Single(await LerContadoresAsync(bd));

        Assert.Equal(serie.Id, contador.SerieId);
        Assert.Equal(bd.A, contador.EmpresaId);
        Assert.Equal(2026, contador.Ano);
        Assert.Equal(1234, contador.UltimoNumero);
        Assert.Equal(Data, contador.UltimaData);
        Assert.Equal(1, contador.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_SegundoContadorDaSerieEAno_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A, numero: 1234, data: Data);
        await using var contexto = bd.Abrir(bd.A);
        contexto.Add(new ContadorSerie(serie.Id, 2026, 1, new DateOnly(2026, 7, 1)));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Single(await LerContadoresAsync(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_ContadorComSerieDeOutraEmpresa_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var deB = await GravarSerieAsync(bd, bd.B);
        await using var contexto = bd.Abrir(bd.A);
        contexto.Add(new ContadorSerie(deB.Id, 2026, 1, new DateOnly(2026, 7, 1)));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Empty(await LerContadoresAsync(bd));
    }

    public static IEnumerable<TheoryDataRow<string, Historico>> TodosOsHistoricos =>
        Sgbds.Com(Historico.SerieAlterada, Historico.SerieEliminada, Historico.ContadorEliminado);

    [Theory]
    [MemberData(nameof(TodosOsHistoricos))]
    public async Task SaveChanges_HistoricoAlteradoOuEliminado_LancaInvalidOperationExceptionEMantemLinhas(string sgbd, Historico historico)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A, numero: 1234, data: Data);
        var ct = TestContext.Current.CancellationToken;
        string esperada;
        await using (var contexto = bd.Abrir(bd.A))
        {
            switch (historico)
            {
                case Historico.SerieAlterada:
                    var alterada = await contexto.Set<Serie>().SingleAsync(ct);
                    contexto.Entry(alterada).Property(s => s.Codigo).CurrentValue = "B";
                    esperada = "Uma série de numeração não se altera nem se apaga.";
                    break;
                case Historico.SerieEliminada:
                    contexto.Remove(await contexto.Set<Serie>().SingleAsync(ct));
                    esperada = "Uma série de numeração não se altera nem se apaga.";
                    break;
                default:
                    contexto.Remove(await contexto.Set<ContadorSerie>().SingleAsync(ct));
                    esperada = "Um contador de série não se apaga.";
                    break;
            }

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.SaveChangesAsync(ct));

            Assert.Equal(esperada, ex.Message);
        }

        var lida = Assert.Single(await LerSeriesAsync(bd, null));
        Assert.Equal("A", lida.Codigo);
        Assert.Equal(1, lida.Versao);
        Assert.Equal(serie.Id, lida.Id);
        Assert.Equal(1234, Assert.Single(await LerContadoresAsync(bd)).UltimoNumero);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_ContadorAlterado_GravaComVersaoSeguinte(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await GravarSerieAsync(bd, bd.A, numero: 1234, data: Data);
        var ct = TestContext.Current.CancellationToken;
        await using (var contexto = bd.Abrir(bd.A))
        {
            var contador = await contexto.Set<ContadorSerie>().SingleAsync(ct);
            contador.UltimoNumero = 1235;
            await contexto.SaveChangesAsync(ct);
        }

        var lido = Assert.Single(await LerContadoresAsync(bd));

        Assert.Equal(1235, lido.UltimoNumero);
        Assert.Equal(2, lido.Versao);
    }
}
