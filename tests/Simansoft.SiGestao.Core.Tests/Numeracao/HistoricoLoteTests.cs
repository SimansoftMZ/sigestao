using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Numeracao;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Numeracao;

public class HistoricoLoteTests(ContentoresSgbd contentores)
{
    public enum Apagar
    {
        Serie,
        Contador,
        ContadorPelaSerie,
        SerieComoBase,
    }

    public enum ActualizarContador
    {
        SoVersao,
        UltimoNumero,
    }

    public enum ActualizarSerie
    {
        Codigo,
        CodigoEVersao,
        VersaoPorNome,
        VersaoComoBase,
    }

    private const string MensagemSerie = "Uma série de numeração não se altera nem se apaga; em lote só se actualiza a Versao.";
    private const string MensagemContador = "Um contador de série não se altera nem se apaga em lote.";

    private static readonly DateOnly Data = new(2026, 6, 30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<BaseTeste> PrepararAsync(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await SeriePersistenciaTests.GravarSerieAsync(bd, bd.A, numero: 1234, data: Data);
        await SeriePersistenciaTests.GravarSerieAsync(bd, bd.B, numero: 1234, data: Data);
        return bd;
    }

    private static async Task AssertLinhasIntactasAsync(BaseTeste bd)
    {
        var series = await SeriePersistenciaTests.LerSeriesAsync(bd, null);
        Assert.Equal(2, series.Count);
        Assert.All(series, s =>
        {
            Assert.Equal("A", s.Codigo);
            Assert.Equal(1, s.Versao);
        });
        var contadores = await SeriePersistenciaTests.LerContadoresAsync(bd);
        Assert.Equal(2, contadores.Count);
        Assert.All(contadores, c =>
        {
            Assert.Equal(1234, c.UltimoNumero);
            Assert.Equal(1, c.Versao);
        });
    }

    public static IEnumerable<TheoryDataRow<string, Apagar>> TodosOsApagar =>
        Sgbds.Com(Apagar.Serie, Apagar.Contador, Apagar.ContadorPelaSerie, Apagar.SerieComoBase);

    [Theory]
    [MemberData(nameof(TodosOsApagar))]
    public async Task ExecuteDelete_SerieOuContador_LancaEMantemLinhas(string sgbd, Apagar apagar)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);

        var esperada = apagar is Apagar.Contador or Apagar.ContadorPelaSerie ? MensagemContador : MensagemSerie;
        Func<Task<int>> tarefa = apagar switch
        {
            Apagar.Serie => () => contexto.Set<Serie>().ExecuteDeleteAsync(Ct),
            Apagar.Contador => () => contexto.Set<ContadorSerie>().ExecuteDeleteAsync(Ct),
            Apagar.ContadorPelaSerie => () => contexto.Set<Serie>().SelectMany(s => s.Contadores).ExecuteDeleteAsync(Ct),
            _ => () => contexto.Set<Serie>().Cast<EntidadeDeEmpresa>().ExecuteDeleteAsync(Ct),
        };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(tarefa);

        Assert.Equal(esperada, ex.Message);
        await AssertLinhasIntactasAsync(bd);
    }

    public static IEnumerable<TheoryDataRow<string, ActualizarContador>> TodosOsActualizarContador =>
        Sgbds.Com(ActualizarContador.SoVersao, ActualizarContador.UltimoNumero);

    [Theory]
    [MemberData(nameof(TodosOsActualizarContador))]
    public async Task ExecuteUpdate_Contador_LancaEMantemLinhas(string sgbd, ActualizarContador caso)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => caso == ActualizarContador.SoVersao
            ? contexto.Set<ContadorSerie>().ExecuteUpdateAsync(
                s => s.SetProperty(c => c.Versao, c => c.Versao + 1), Ct)
            : contexto.Set<ContadorSerie>().ExecuteUpdateAsync(
                s => s.SetProperty(c => c.UltimoNumero, 9999).SetProperty(c => c.Versao, c => c.Versao + 1), Ct));

        Assert.Equal(MensagemContador, ex.Message);
        await AssertLinhasIntactasAsync(bd);
    }

    public static IEnumerable<TheoryDataRow<string, ActualizarSerie>> TodosOsActualizarSerie =>
        Sgbds.Com(ActualizarSerie.Codigo, ActualizarSerie.CodigoEVersao, ActualizarSerie.VersaoPorNome, ActualizarSerie.VersaoComoBase);

    [Theory]
    [MemberData(nameof(TodosOsActualizarSerie))]
    public async Task ExecuteUpdate_SerieAlemDaVersao_LancaEMantemLinhas(string sgbd, ActualizarSerie caso)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);

        Func<Task<int>> tarefa = caso switch
        {
            ActualizarSerie.Codigo => () => contexto.Set<Serie>().ExecuteUpdateAsync(
                s => s.SetProperty(x => x.Codigo, "B"), Ct),
            ActualizarSerie.CodigoEVersao => () => contexto.Set<Serie>().ExecuteUpdateAsync(
                s => s.SetProperty(x => x.Codigo, "B").SetProperty(x => x.Versao, x => x.Versao + 1), Ct),
            ActualizarSerie.VersaoPorNome => () => contexto.Set<Serie>().ExecuteUpdateAsync(
                s => s.SetProperty(x => EF.Property<int>(x, "Versao"), x => EF.Property<int>(x, "Versao") + 1), Ct),
            _ => () => contexto.Set<Serie>().Cast<EntidadeDeEmpresa>().ExecuteUpdateAsync(
                s => s.SetProperty(x => x.Versao, x => x.Versao + 1), Ct),
        };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(tarefa);

        Assert.Equal(MensagemSerie, ex.Message);
        await AssertLinhasIntactasAsync(bd);
    }

    public enum SoVersaoRecusada
    {
        FiltroIgnorado,
        FonteProjectada,
    }

    public static IEnumerable<TheoryDataRow<string, SoVersaoRecusada>> TodosOsSoVersaoRecusada =>
        Sgbds.Com(SoVersaoRecusada.FiltroIgnorado, SoVersaoRecusada.FonteProjectada);

    [Theory]
    [MemberData(nameof(TodosOsSoVersaoRecusada))]
    public async Task ExecuteUpdate_SerieSoVersao_MantemRecusasDoIsolamento(string sgbd, SoVersaoRecusada caso)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);

        var esperada = caso == SoVersaoRecusada.FiltroIgnorado
            ? "Uma escrita em lote não pode ignorar o filtro da empresa."
            : "Forma não reconhecida de actualização em lote; recusada.";
        Func<Task<int>> tarefa = caso switch
        {
            SoVersaoRecusada.FiltroIgnorado => () => contexto.Set<Serie>().IgnoreQueryFilters().ExecuteUpdateAsync(
                s => s.SetProperty(x => x.Versao, x => x.Versao + 1), Ct),
            _ => () => contexto.Set<Serie>().Select(s => s).ExecuteUpdateAsync(
                s => s.SetProperty(x => x.Versao, x => x.Versao + 1), Ct),
        };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(tarefa);

        Assert.Equal(esperada, ex.Message);
        await AssertLinhasIntactasAsync(bd);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecuteUpdate_SerieSoVersao_ActualizaSoNaEmpresaActiva(string sgbd)
    {
        var bd = await PrepararAsync(sgbd);
        var series = await SeriePersistenciaTests.LerSeriesAsync(bd, null);
        var deA = series.Single(s => s.EmpresaId == bd.A);
        var deB = series.Single(s => s.EmpresaId == bd.B);
        await using var contexto = bd.Abrir(bd.A);

        var emB = await contexto.Set<Serie>().Where(s => s.Id == deB.Id).ExecuteUpdateAsync(
            s => s.SetProperty(x => x.Versao, x => x.Versao + 1), Ct);
        var emA = await contexto.Set<Serie>().Where(s => s.Id == deA.Id).ExecuteUpdateAsync(
            s => s.SetProperty(x => x.Versao, x => x.Versao + 1), Ct);

        Assert.Equal(0, emB);
        Assert.Equal(1, emA);
        var lidas = await SeriePersistenciaTests.LerSeriesAsync(bd, null);
        Assert.Equal(2, Assert.Single(lidas, s => s.EmpresaId == bd.A).Versao);
        Assert.Equal(1, Assert.Single(lidas, s => s.EmpresaId == bd.B).Versao);
        Assert.All(lidas, s => Assert.Equal("A", s.Codigo));
    }
}
