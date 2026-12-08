using Npgsql;

using Simansoft.SiGestao.Core.Numeracao;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Numeracao;

/// <summary>Colecção sem paralelismo: o teste das 50 tarefas usa 50 ligações numa base.</summary>
[CollectionDefinition(nameof(NumeradorConcorrenciaTests), DisableParallelization = true)]
public sealed class NumeradorConcorrenciaColecao;

[Collection(nameof(NumeradorConcorrenciaTests))]
public class NumeradorConcorrenciaTests(ContentoresSgbd contentores)
{
    private const int Tarefas = 50;

    private static readonly DateOnly Data = new(2026, 7, 1);

    // O prazo cobre o arranque do contentor; a parte concorrente demora segundos.
    [Theory(Timeout = 300_000)]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_50TarefasNaMesmaSerie_Numeros1a50SemRepeticoesNemBuracos(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await NumeradorTests.GravarSerieAsync(bd, bd.A);
        if (sgbd == ContentoresSgbd.PostgreSql)
        {
            // Liberta as ligações que os testes anteriores deixaram no pool, para caberem as 50.
            NpgsqlConnection.ClearAllPools();
        }

        var largada = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tarefas = Enumerable.Range(0, Tarefas).Select(_ => Task.Run(async () =>
        {
            await largada.Task;
            await using var contexto = bd.Abrir(bd.A);
            await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
            var numero = await NumeradorTests.NumerarAsync(contexto, serie.Id, Data);
            await transaccao.CommitAsync(ct);
            return numero.Numero;
        }, ct)).ToArray();
        largada.SetResult();

        var numeros = await Task.WhenAll(tarefas);

        Assert.Equal(Enumerable.Range(1, Tarefas), numeros.Order());
        var contador = Assert.Single(await NumeradorTests.LerContadoresAsync(bd));
        Assert.Equal((Tarefas, Tarefas), (contador.UltimoNumero, contador.Versao));
        Assert.Equal(Tarefas + 1, (await NumeradorTests.LerSerieAsync(bd, serie.Id)).Versao);
    }

    // O prazo cobre o arranque do contentor; a parte concorrente demora segundos.
    [Theory(Timeout = 300_000)]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_SerieAComTransaccaoAberta_SerieBNumeraNoPrazo(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serieA = await NumeradorTests.GravarSerieAsync(bd, bd.A, "A", continuacao: true);
        var serieB = await NumeradorTests.GravarSerieAsync(bd, bd.A, "B");
        await using var contexto1 = bd.Abrir(bd.A);
        await using var contexto2 = bd.Abrir(bd.A);
        await using var transaccao1 = await contexto1.Database.BeginTransactionAsync(ct);
        await using var transaccao2 = await contexto2.Database.BeginTransactionAsync(ct);
        await NumeradorTests.NumerarAsync(contexto1, serieA.Id, Data);

        var tarefaB = NumeradorTests.NumerarAsync(contexto2, serieB.Id, Data);
        NumeroDocumento numeroB;
        try
        {
            numeroB = await tarefaB.WaitAsync(TimeSpan.FromSeconds(5), ct);
        }
        catch (TimeoutException)
        {
            // Liberta o bloqueio e espera por B, com prazo, para descartar os contextos sem comandos em curso.
            await transaccao1.RollbackAsync(ct);
            await Task.WhenAny(tarefaB, Task.Delay(TimeSpan.FromSeconds(30), ct));
            Assert.Fail("A série B não numerou em 5 s com a transacção da série A aberta.");
            return;
        }

        Assert.Equal("FT B2026/1", numeroB.ToString());
        await transaccao2.CommitAsync(ct);
        await transaccao1.CommitAsync(ct);
        var contadorA = Assert.Single(await NumeradorTests.LerContadoresAsync(bd), c => c.SerieId == serieA.Id);
        Assert.Equal(1235, contadorA.UltimoNumero);
    }

    // Prova o bloqueio da série sem depender de as tarefas se sobreporem.
    [Theory(Timeout = 300_000)]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_MesmaSerieComTransaccaoAberta_SegundaEsperaPeloCommit(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await NumeradorTests.GravarSerieAsync(bd, bd.A, continuacao: true);
        await using var contexto1 = bd.Abrir(bd.A);
        await using var contexto2 = bd.Abrir(bd.A);
        await using var transaccao1 = await contexto1.Database.BeginTransactionAsync(ct);
        await using var transaccao2 = await contexto2.Database.BeginTransactionAsync(ct);
        var primeiro = await NumeradorTests.NumerarAsync(contexto1, serie.Id, Data);

        var tarefa2 = NumeradorTests.NumerarAsync(contexto2, serie.Id, Data);
        if (await Task.WhenAny(tarefa2, Task.Delay(TimeSpan.FromSeconds(2), ct)) == tarefa2)
        {
            // Deixa passar a excepção da segunda numeração, se a houver.
            await tarefa2;
            Assert.Fail("A segunda numeração terminou com a transacção da primeira aberta.");
        }

        await transaccao1.CommitAsync(ct);
        var segundo = await tarefa2.WaitAsync(TimeSpan.FromSeconds(30), ct);
        await transaccao2.CommitAsync(ct);

        Assert.Equal((1235, 1236), (primeiro.Numero, segundo.Numero));
        var contador = Assert.Single(await NumeradorTests.LerContadoresAsync(bd));
        Assert.Equal((1236, 3), (contador.UltimoNumero, contador.Versao));
    }
}
