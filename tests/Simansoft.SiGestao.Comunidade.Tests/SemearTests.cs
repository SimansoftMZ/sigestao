using System.Data.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

using Simansoft.SiGestao.Comunidade.Data;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Numeracao;
using Simansoft.SiGestao.SampleData;
using Simansoft.SiGestao.SampleData.Cenarios;
using Simansoft.SiGestao.Testing;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Comunidade.Tests;

public class SemearTests(ContentoresSgbd contentores)
{
    private static async Task<int> ExecutarAsync(
        string sgbd, string cadeia, StringWriter saida, StringWriter erro, params string[] comando) =>
        await Comandos.ExecutarAsync(
            [.. comando, $"--Sgbd={sgbd}", $"--ConnectionStrings:SiGestao={cadeia}"], TextReader.Null, saida, erro);

    private static async Task MigrarAsync(string sgbd, string cadeia)
    {
        using var saida = new StringWriter();
        using var erro = new StringWriter();
        var codigo = await ExecutarAsync(sgbd, cadeia, saida, erro, "migrar");
        Assert.True(codigo == 0, erro.ToString());
    }

    private static ComunidadeDbContext Abrir(ContentorSgbd contentor, string cadeia, EmpresaActual actual, params IInterceptor[] interceptores)
    {
        var opcoes = contentor.Configurar(new DbContextOptionsBuilder<ComunidadeDbContext>(), cadeia);
        opcoes.AddInterceptors(interceptores);
        return new ComunidadeDbContext(opcoes.Options, actual);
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
        await using var contexto = Abrir(contentor, cadeia, new EmpresaActual());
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
        await using var contexto = Abrir(contentor, cadeia, new EmpresaActual());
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
        var pontoA = new PontoDeEncontro(lidoA, lidoB);
        var pontoB = new PontoDeEncontro(lidoB, lidoA);

        var tarefaA = Record.ExceptionAsync(() => Semeador.SemearAsync(a => Abrir(contentor, cadeia, a, pontoA), new Demonstracao(), ct)).AsTask();
        var tarefaB = Record.ExceptionAsync(() => Semeador.SemearAsync(a => Abrir(contentor, cadeia, a, pontoB), new CenarioPt(), ct)).AsTask();
        var excepcoes = await Task.WhenAll(tarefaA, tarefaB);

        Assert.Single(excepcoes, e => e is null);
        var falha = Assert.Single(excepcoes, e => e is not null);
        // No SQL Server, a estratégia de execução por omissão do EF embrulha o deadlock numa InvalidOperationException.
        Assert.True(
            falha is DbUpdateException or DbException
                || falha is InvalidOperationException { InnerException: DbUpdateException or DbException },
            falha!.ToString());
        await using var leitura = Abrir(contentor, cadeia, new EmpresaActual());
        var total = await leitura.Set<Empresa>().CountAsync(ct);
        Assert.Equal(excepcoes[0] is null ? 23 : 1, total);
        var series = await leitura.Set<Serie>().IgnoreQueryFilters().AsNoTracking().CountAsync(ct);
        Assert.Equal(excepcoes[0] is null ? 26 : 0, series);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecutarAsync_SemearDemonstracao_GravaSeriesEContinuacao(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        await MigrarAsync(sgbd, cadeia);
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await ExecutarAsync(sgbd, cadeia, saida, erro, "semear", "--cenario", "Demonstracao");

        Assert.True(codigo == 0, erro.ToString());
        await using var contexto = Abrir(contentor, cadeia, new EmpresaActual());
        var empresas = await contexto.Set<Empresa>().ToListAsync(ct);
        var series = await contexto.Set<Serie>().IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);
        var lidas = series
            .Join(empresas, s => s.EmpresaId, e => e.Id, (s, e) => (e.NumeroFiscal, s.TipoDocumento, s.Codigo))
            .OrderBy(x => x)
            .ToList();
        var cenario = new Demonstracao();
        var esperadas = cenario.CriarEmpresas()
            .SelectMany(e => cenario.CriarSeries(e).Select(s => (e.NumeroFiscal, s.TipoDocumento, s.Codigo)))
            .OrderBy(x => x)
            .ToList();
        Assert.Equal(26, lidas.Count);
        Assert.Equal(esperadas, lidas);
        var contadores = await contexto.Set<ContadorSerie>().IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);
        var contador = Assert.Single(contadores);
        var primeira = empresas.Single(e => e.NumeroFiscal == "400000001");
        var ftA = series.Single(s => s.Id == contador.SerieId);
        Assert.Equal(primeira.Id, ftA.EmpresaId);
        Assert.Equal(("FT", "A"), (ftA.TipoDocumento, ftA.Codigo));
        Assert.Equal((2026, 1234, new DateOnly(2026, 6, 30)), (contador.Ano, contador.UltimoNumero, contador.UltimaData));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_FtAPrimeiraFixaDepoisDeSemear_DaFtA20261235(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        await MigrarAsync(sgbd, cadeia);
        using var saida = new StringWriter();
        using var erro = new StringWriter();
        var codigo = await ExecutarAsync(sgbd, cadeia, saida, erro, "semear", "--cenario", "Demonstracao");
        Assert.True(codigo == 0, erro.ToString());
        await using var leitura = Abrir(contentor, cadeia, new EmpresaActual());
        var primeira = await leitura.Set<Empresa>().SingleAsync(e => e.NumeroFiscal == "400000001", ct);
        var actual = new EmpresaActual();
        actual.Definir(primeira.Id);
        await using var contexto = Abrir(contentor, cadeia, actual);
        await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
        var serieId = (await contexto.Set<Serie>().AsNoTracking().SingleAsync(s => s.TipoDocumento == "FT" && s.Codigo == "A", ct)).Id;
        var numerador = new Numerador(new RelogioFixo(new DateTimeOffset(2026, 7, 2, 12, 0, 0, TimeSpan.Zero)));

        var numero = await numerador.NumerarAsync(contexto, serieId, new DateOnly(2026, 7, 1), ct);

        Assert.Equal("FT A2026/1235", numero.ToString());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SemearAsync_FalhaNasSeriesDeUmaEmpresa_NaoGravaNada(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        await MigrarAsync(sgbd, cadeia);

        await Assert.ThrowsAnyAsync<DbUpdateException>(
            () => Semeador.SemearAsync(a => Abrir(contentor, cadeia, a), new CenarioSerieRepetida(), ct));

        await using var leitura = Abrir(contentor, cadeia, new EmpresaActual());
        Assert.Equal(0, await leitura.Set<Empresa>().CountAsync(ct));
        Assert.Equal(0, await leitura.Set<Serie>().IgnoreQueryFilters().AsNoTracking().CountAsync(ct));
    }

    // A repetição automática liga-se no provedor; o kit de testes não a configura.
    private static ComunidadeDbContext AbrirComRepeticao(string sgbd, string cadeia, EmpresaActual actual)
    {
        var opcoes = new DbContextOptionsBuilder<ComunidadeDbContext>();
        if (sgbd == Sgbd.PostgreSql)
        {
            opcoes.UseNpgsql(cadeia, o => o.EnableRetryOnFailure());
        }
        else
        {
            opcoes.UseSqlServer(cadeia, o => o.EnableRetryOnFailure());
        }

        return new ComunidadeDbContext(opcoes.Options, actual);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SemearAsync_RepeticaoAutomaticaForaDaEstrategia_LancaENaoGrava(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        await MigrarAsync(sgbd, cadeia);

        var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Semeador.SemearAsync(a => AbrirComRepeticao(sgbd, cadeia, a), new Demonstracao(), ct));

        // A recusa é a do EF, que manda usar a estratégia de execução; não é a do Semeador.
        Assert.Contains("CreateExecutionStrategy", excepcao.Message);
        await using var leitura = Abrir(contentor, cadeia, new EmpresaActual());
        Assert.Equal(0, await leitura.Set<Empresa>().CountAsync(ct));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SemearAsync_RepeticaoAutomaticaDentroDaEstrategia_GravaEmpresasESeries(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        await MigrarAsync(sgbd, cadeia);
        await using var contexto = AbrirComRepeticao(sgbd, cadeia, new EmpresaActual());
        var estrategia = contexto.Database.CreateExecutionStrategy();

        await estrategia.ExecuteAsync(
            () => Semeador.SemearAsync(a => AbrirComRepeticao(sgbd, cadeia, a), new Demonstracao(), ct));

        await using var leitura = Abrir(contentor, cadeia, new EmpresaActual());
        Assert.Equal(23, await leitura.Set<Empresa>().CountAsync(ct));
        Assert.Equal(26, await leitura.Set<Serie>().IgnoreQueryFilters().AsNoTracking().CountAsync(ct));
    }

    [Theory]
    [InlineData("--cenario=Xpto")]
    [InlineData("--Outra=valor")]
    public async Task ExecutarAsync_SemearCenarioInexistente_ListaCenarios(string opcao)
    {
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await Comandos.ExecutarAsync(
            ["semear", opcao, "--Sgbd=PostgreSql", "--ConnectionStrings:SiGestao=Host=ficticio;Database=x"], TextReader.Null, saida, erro);

        Assert.NotEqual(0, codigo);
        Assert.Contains("Demonstracao", erro.ToString());
    }

    private sealed class CenarioPt : Cenario
    {
        public override string Nome => "Pt";

        public override IReadOnlyList<Empresa> CriarEmpresas() => [new Empresa("Empresa PT, Lda", "PT", "500000001", "Europe/Lisbon")];
    }

    private sealed class CenarioSerieRepetida : Cenario
    {
        public override string Nome => "SerieRepetida";

        public override IReadOnlyList<Empresa> CriarEmpresas() => [new Empresa("Empresa PT, Lda", "PT", "500000001", "Europe/Lisbon")];

        public override IReadOnlyList<SerieFicticia> CriarSeries(Empresa empresa) => [new SerieFicticia("FT", "A"), new SerieFicticia("FT", "A")];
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
