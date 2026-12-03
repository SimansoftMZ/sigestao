using System.Data.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

using Simansoft.SiGestao.Comunidade.Data;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.SampleData;
using Simansoft.SiGestao.SampleData.Cenarios;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Comunidade.Tests;

public class SemearTests(ContentoresSgbd contentores)
{
    private static async Task<int> ExecutarAsync(
        string sgbd, string cadeia, StringWriter saida, StringWriter erro, params string[] comando) =>
        await Comandos.ExecutarAsync(
            [.. comando, $"--Sgbd={sgbd}", $"--ConnectionStrings:SiGestao={cadeia}"], saida, erro);

    private static async Task MigrarAsync(string sgbd, string cadeia)
    {
        using var saida = new StringWriter();
        using var erro = new StringWriter();
        var codigo = await ExecutarAsync(sgbd, cadeia, saida, erro, "migrar");
        Assert.True(codigo == 0, erro.ToString());
    }

    private static ComunidadeDbContext Abrir(ContentorSgbd contentor, string cadeia, params IInterceptor[] interceptores)
    {
        var opcoes = contentor.Configurar(new DbContextOptionsBuilder<ComunidadeDbContext>(), cadeia);
        opcoes.AddInterceptors(interceptores);
        return new ComunidadeDbContext(opcoes.Options, new EmpresaActual());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecutarAsync_SemearDemonstracao_Grava23Empresas(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        await MigrarAsync(sgbd, cadeia);
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await ExecutarAsync(sgbd, cadeia, saida, erro, "semear", "--cenario", "Demonstracao");

        Assert.True(codigo == 0, erro.ToString());
        await using var contexto = Abrir(contentor, cadeia);
        var lidas = (await contexto.Set<Empresa>().ToListAsync(ct)).OrderBy(e => e.NumeroFiscal).ToList();
        var esperadas = new Demonstracao().CriarEmpresas().OrderBy(e => e.NumeroFiscal).ToList();
        Assert.Equal(23, lidas.Count);
        Assert.Equal(
            esperadas.Select(e => (e.Nome, e.Pais, e.NumeroFiscal, e.Fuso)),
            lidas.Select(e => (e.Nome, e.Pais, e.NumeroFiscal, e.Fuso)));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecutarAsync_SemearBaseComEmpresas_SaiComErroENaoAltera(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        await MigrarAsync(sgbd, cadeia);
        using var saida1 = new StringWriter();
        using var erro1 = new StringWriter();
        Assert.Equal(0, await ExecutarAsync(sgbd, cadeia, saida1, erro1, "semear", "--cenario", "Demonstracao"));
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await ExecutarAsync(sgbd, cadeia, saida, erro, "semear", "--cenario", "Demonstracao");

        Assert.NotEqual(0, codigo);
        Assert.Contains("já tem empresas", erro.ToString());
        await using var contexto = Abrir(contentor, cadeia);
        Assert.Equal(23, await contexto.Set<Empresa>().CountAsync(ct));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecutarAsync_SemearComMigracoesPendentes_SaiComErro(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await ExecutarAsync(sgbd, cadeia, saida, erro, "semear", "--cenario", "Demonstracao");

        Assert.NotEqual(0, codigo);
        Assert.Contains("migrar", erro.ToString());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SemearAsync_DoisEmSimultaneo_SoUmGrava(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        await MigrarAsync(sgbd, cadeia);
        var lidoA = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lidoB = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var contextoA = Abrir(contentor, cadeia, new PontoDeEncontro(lidoA, lidoB));
        await using var contextoB = Abrir(contentor, cadeia, new PontoDeEncontro(lidoB, lidoA));

        var tarefaA = Record.ExceptionAsync(() => Semeador.SemearAsync(contextoA, new Demonstracao(), ct)).AsTask();
        var tarefaB = Record.ExceptionAsync(() => Semeador.SemearAsync(contextoB, new CenarioPt(), ct)).AsTask();
        var excepcoes = await Task.WhenAll(tarefaA, tarefaB);

        Assert.Single(excepcoes, e => e is null);
        var falha = Assert.Single(excepcoes, e => e is not null);
        // No SQL Server, a estratégia de execução por omissão do EF embrulha o deadlock numa InvalidOperationException.
        Assert.True(
            falha is DbUpdateException or DbException
                || falha is InvalidOperationException { InnerException: DbUpdateException or DbException },
            falha!.ToString());
        await using var leitura = Abrir(contentor, cadeia);
        var total = await leitura.Set<Empresa>().CountAsync(ct);
        Assert.Equal(excepcoes[0] is null ? 23 : 1, total);
    }

    [Theory]
    [InlineData("--cenario=Xpto")]
    [InlineData("--Outra=valor")]
    public async Task ExecutarAsync_SemearCenarioInexistente_ListaCenarios(string opcao)
    {
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await Comandos.ExecutarAsync(
            ["semear", opcao, "--Sgbd=PostgreSql", "--ConnectionStrings:SiGestao=Host=ficticio;Database=x"], saida, erro);

        Assert.NotEqual(0, codigo);
        Assert.Contains("Demonstracao", erro.ToString());
    }

    private sealed class CenarioPt : Cenario
    {
        public override string Nome => "Pt";

        public override IReadOnlyList<Empresa> CriarEmpresas() => [new Empresa("Empresa PT, Lda", "PT", "500000001", "Europe/Lisbon")];
    }

    // Na primeira leitura assinala que leu e espera que o outro contexto também tenha lido.
    private sealed class PontoDeEncontro(TaskCompletionSource eu, TaskCompletionSource outro) : DbCommandInterceptor
    {
        private int _primeira = 1;

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand comando, CommandExecutedEventData dados, DbDataReader resultado, CancellationToken cancelamento = default)
        {
            if (Interlocked.Exchange(ref _primeira, 0) == 1)
            {
                eu.TrySetResult();
                await outro.Task.WaitAsync(cancelamento);
            }

            return resultado;
        }
    }
}
