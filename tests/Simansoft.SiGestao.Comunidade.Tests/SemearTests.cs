using System.Data.Common;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Comunidade.Data;
using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Numeracao;
using Simansoft.SiGestao.SampleData;
using Simansoft.SiGestao.SampleData.Cenarios;
using Simansoft.SiGestao.Testing;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Comunidade.Tests;

public class SemearTests(ContentoresSgbd contentores)
{
    private const string PalavraPasse = "palavra-passe-demo";

    private static readonly CatalogoPermissoes Catalogo =
        new([PermissoesBase.AcessosGerir, PermissoesBase.UtilizadoresRedefinirPalavraPasse]);

    private static Task<int> ExecutarAsync(
        string sgbd, string cadeia, StringWriter saida, StringWriter erro, params string[] comando) =>
        ExecutarComEntradaAsync(sgbd, cadeia, PalavraPasse + "\n", saida, erro, comando);

    private static async Task<int> ExecutarComEntradaAsync(
        string sgbd, string cadeia, string entrada, StringWriter saida, StringWriter erro, params string[] comando) =>
        await Comandos.ExecutarAsync(
            [.. comando, $"--Sgbd={sgbd}", $"--ConnectionStrings:SiGestao={cadeia}"], new StringReader(entrada), saida, erro);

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
        return new ComunidadeDbContext(opcoes.Options, actual, new ContextoAuditoria(TimeProvider.System));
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
        Assert.DoesNotContain(PalavraPasse, saida.ToString() + erro.ToString());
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
        Assert.DoesNotContain(PalavraPasse, saida.ToString() + erro.ToString());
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
        Assert.DoesNotContain(PalavraPasse, saida.ToString() + erro.ToString());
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

        var tarefaA = Record.ExceptionAsync(() => Semeador.SemearAsync(a => Abrir(contentor, cadeia, a, pontoA), new Demonstracao(), Catalogo, () => "hash-ficticio", ct)).AsTask();
        var tarefaB = Record.ExceptionAsync(() => Semeador.SemearAsync(a => Abrir(contentor, cadeia, a, pontoB), new CenarioPt(), Catalogo, () => "hash-ficticio", ct)).AsTask();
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
        Assert.Equal(excepcoes[0] is null ? 28 : 0, await leitura.Set<Utilizador>().CountAsync(ct));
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
        Assert.DoesNotContain(PalavraPasse, saida.ToString() + erro.ToString());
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
        Assert.DoesNotContain(PalavraPasse, saida.ToString() + erro.ToString());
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
            () => Semeador.SemearAsync(a => Abrir(contentor, cadeia, a), new CenarioSerieRepetida(), Catalogo, () => "hash-ficticio", ct));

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

        return new ComunidadeDbContext(opcoes.Options, actual, new ContextoAuditoria(TimeProvider.System));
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
            () => Semeador.SemearAsync(a => AbrirComRepeticao(sgbd, cadeia, a), new Demonstracao(), Catalogo, () => "hash-ficticio", ct));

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
            () => Semeador.SemearAsync(a => AbrirComRepeticao(sgbd, cadeia, a), new Demonstracao(), Catalogo, () => "hash-ficticio", ct));

        await using var leitura = Abrir(contentor, cadeia, new EmpresaActual());
        Assert.Equal(23, await leitura.Set<Empresa>().CountAsync(ct));
        Assert.Equal(26, await leitura.Set<Serie>().IgnoreQueryFilters().AsNoTracking().CountAsync(ct));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecutarAsync_SemearDemonstracao_GravaUtilizadoresPerfisEAcessos(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        await MigrarAsync(sgbd, cadeia);
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await ExecutarAsync(sgbd, cadeia, saida, erro, "semear", "--cenario", "Demonstracao");

        Assert.True(codigo == 0, erro.ToString());
        Assert.DoesNotContain(PalavraPasse, saida.ToString() + erro.ToString());
        await using var contexto = Abrir(contentor, cadeia, new EmpresaActual());
        var utilizadores = await contexto.Set<Utilizador>().ToListAsync(ct);
        Assert.Equal(28, utilizadores.Count);
        Assert.All(utilizadores, u =>
        {
            Assert.False(string.IsNullOrEmpty(u.HashPalavraPasse));
            Assert.False(u.MudarPalavraPasse);
            Assert.True(u.EmailConfirmado);
        });
        Assert.Equal(28, utilizadores.Select(u => u.HashPalavraPasse).Distinct().Count());
        var perfis = await contexto.Set<Perfil>().IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);
        Assert.Equal(29, perfis.Count);
        Assert.Equal(23, perfis.Count(p => p.Administrador));
        var empresas = await contexto.Set<Empresa>().ToListAsync(ct);
        var acessos = await contexto.Set<Acesso>().IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);
        Assert.Equal(29, acessos.Count);
        var lidos = acessos
            .Select(a => (
                empresas.Single(e => e.Id == a.EmpresaId).NumeroFiscal,
                utilizadores.Single(u => u.Id == a.UtilizadorId).Email,
                perfis.Single(p => p.Id == a.PerfilId).Nome))
            .OrderBy(x => x)
            .ToList();
        var cenario = new Demonstracao();
        var esperados = cenario.CriarEmpresas()
            .SelectMany(e => cenario.CriarAcessos(e).Select(a => (e.NumeroFiscal, a.Email, a.Perfil)))
            .OrderBy(x => x)
            .ToList();
        Assert.Equal(esperados, lidos);

        var registos = await contexto.Set<RegistoAuditoria>().IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);
        foreach (var entidade in new[] { "Utilizador", "Empresa", "Perfil", "Acesso" })
        {
            Assert.Contains(registos, r => r.Entidade == entidade && r.Accao == "Criacao");
        }

        Assert.All(registos, r =>
        {
            Assert.Equal("Comando", r.Origem);
            Assert.Null(r.AutorId);
            Assert.Null(r.Ip);
        });
        Assert.Single(registos.Select(r => r.Correlacao).Distinct());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecutarAsync_SemearDemonstracao_AdministradorEntraEContabilistaVeTresEmpresas(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var cadeia = (await contentores.ObterAsync(sgbd, ct)).NovaBase();
        await MigrarAsync(sgbd, cadeia);
        using var saida = new StringWriter();
        using var erro = new StringWriter();
        var codigo = await ExecutarAsync(sgbd, cadeia, saida, erro, "semear", "--cenario", "Demonstracao");
        Assert.True(codigo == 0, erro.ToString());
        Assert.DoesNotContain(PalavraPasse, saida.ToString() + erro.ToString());
        await using var host = await HostComunidade.CriarAsync(sgbd: sgbd, cadeiaLigacao: cadeia);

        using var admin = await EntrarAsync(host, "admin@exemplo.test");
        Assert.Equal(200, (int)admin.StatusCode);

        using var contabilista = await EntrarAsync(host, "contabilista@exemplo.test");
        Assert.Equal(200, (int)contabilista.StatusCode);
        using var tokens = JsonDocument.Parse(await contabilista.Content.ReadAsStringAsync(ct));
        using var pedido = new HttpRequestMessage(HttpMethod.Get, "/v1/seguranca/eu");
        pedido.Headers.Authorization = new("Bearer", tokens.RootElement.GetProperty("accessToken").GetString());
        using var eu = await host.Cliente.SendAsync(pedido, ct);
        Assert.Equal(200, (int)eu.StatusCode);
        using var corpo = JsonDocument.Parse(await eu.Content.ReadAsStringAsync(ct));
        var empresas = corpo.RootElement.GetProperty("empresas").EnumerateArray().ToList();
        var fixas = new Demonstracao().CriarEmpresas().Take(3).Select(e => e.Nome).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(fixas, empresas.Select(e => e.GetProperty("nome").GetString()!).Order(StringComparer.Ordinal));
        Assert.All(empresas, e => Assert.Equal("Consulta", e.GetProperty("perfil").GetString()));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecutarAsync_SemearPalavraPasseCurta_RecusaSemGravar(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        await MigrarAsync(sgbd, cadeia);
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await ExecutarComEntradaAsync(sgbd, cadeia, "onze-carac.\n", saida, erro, "semear", "--cenario", "Demonstracao");

        Assert.NotEqual(0, codigo);
        Assert.Contains("12 caracteres", erro.ToString());
        Assert.DoesNotContain("onze-carac.", saida.ToString() + erro.ToString());
        await using var contexto = Abrir(contentor, cadeia, new EmpresaActual());
        Assert.Equal(0, await contexto.Set<Empresa>().CountAsync(ct));
        Assert.Equal(0, await contexto.Set<Utilizador>().CountAsync(ct));
    }

    [Fact]
    public async Task ExecutarAsync_SemearEntradaVazia_Recusa()
    {
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await Comandos.ExecutarAsync(
            ["semear", "--cenario", "Demonstracao", "--Sgbd=PostgreSql", "--ConnectionStrings:SiGestao=Host=ficticio;Database=x"],
            new StringReader(string.Empty), saida, erro);

        Assert.NotEqual(0, codigo);
        Assert.Contains("entrada padrão", erro.ToString());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecutarAsync_SemearBaseSoComAdministrador_RecusaENaoAltera(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        await MigrarAsync(sgbd, cadeia);
        using var saida1 = new StringWriter();
        using var erro1 = new StringWriter();
        var criado = await ExecutarAsync(sgbd, cadeia, saida1, erro1, "criar-administrador", "--email=admin@exemplo.test", "--nome=Administrador");
        Assert.True(criado == 0, erro1.ToString());
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await ExecutarAsync(sgbd, cadeia, saida, erro, "semear", "--cenario", "Demonstracao");

        Assert.NotEqual(0, codigo);
        Assert.Contains("já tem utilizadores", erro.ToString());
        Assert.DoesNotContain(PalavraPasse, saida.ToString() + erro.ToString());
        await using var contexto = Abrir(contentor, cadeia, new EmpresaActual());
        Assert.Equal(1, await contexto.Set<Utilizador>().CountAsync(ct));
        Assert.Equal(0, await contexto.Set<Empresa>().CountAsync(ct));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SemearAsync_AcessoSemAdministrador_LancaENaoGrava(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        await MigrarAsync(sgbd, cadeia);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Semeador.SemearAsync(a => Abrir(contentor, cadeia, a), new CenarioSemAdministrador(), Catalogo, () => "hash-ficticio", ct));

        await using var leitura = Abrir(contentor, cadeia, new EmpresaActual());
        Assert.Equal(0, await leitura.Set<Empresa>().CountAsync(ct));
        Assert.Equal(0, await leitura.Set<Utilizador>().CountAsync(ct));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SemearAsync_AcessoComEmailDesconhecido_LancaENaoGrava(string sgbd) =>
        await AssertAcessoInvalidoAsync(sgbd, new CenarioAcessos([new AcessoFicticio("outro@exemplo.test", "Administrador")]));

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SemearAsync_AcessoComPerfilDesconhecido_LancaENaoGrava(string sgbd) =>
        await AssertAcessoInvalidoAsync(sgbd, new CenarioAcessos(
            [new AcessoFicticio("rita@exemplo.test", "Administrador"), new AcessoFicticio("joao@exemplo.test", "Inexistente")]));

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SemearAsync_AcessoComEmailEmOutraFormaUnicode_Grava(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        await MigrarAsync(sgbd, cadeia);
        // A conta tem «ã» composto; o acesso usa «a» seguido do til combinante e maiúsculas.
        var cenario = new CenarioAcessos(
            [new AcessoFicticio("rita@exemplo.test", "Administrador"), new AcessoFicticio("JOA\u0303O@exemplo.test", "Administrador")]);

        await Semeador.SemearAsync(a => Abrir(contentor, cadeia, a), cenario, Catalogo, () => "hash-ficticio", ct);

        await using var leitura = Abrir(contentor, cadeia, new EmpresaActual());
        Assert.Equal(1, await leitura.Set<Empresa>().CountAsync(ct));
        Assert.Equal(2, await leitura.Set<Acesso>().IgnoreQueryFilters().AsNoTracking().CountAsync(ct));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecutarAsync_SemearDemonstracao_GravaConvitePendente(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        await MigrarAsync(sgbd, cadeia);
        using var saida = new StringWriter();
        using var erro = new StringWriter();
        var antes = DateTime.UtcNow;

        var codigo = await ExecutarAsync(sgbd, cadeia, saida, erro, "semear", "--cenario", "Demonstracao");

        var depois = DateTime.UtcNow;
        Assert.True(codigo == 0, erro.ToString());
        await using var contexto = Abrir(contentor, cadeia, new EmpresaActual());
        var convite = Assert.Single(await contexto.Set<Convite>().IgnoreQueryFilters().AsNoTracking().ToListAsync(ct));
        var primeira = await contexto.Set<Empresa>().SingleAsync(e => e.NumeroFiscal == "400000001", ct);
        Assert.Equal(primeira.Id, convite.EmpresaId);
        Assert.Equal("convidado@exemplo.test", convite.Email);
        Assert.Equal(EstadoConvite.Pendente, convite.Estado);
        var consulta = await contexto.Set<Perfil>().IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.EmpresaId == primeira.Id && p.Nome == "Consulta", ct);
        Assert.Equal(consulta.Id, convite.PerfilId);
        var admin = await contexto.Set<Utilizador>().SingleAsync(u => u.Email == "admin.400000001@exemplo.test", ct);
        Assert.Equal(admin.Id, convite.ConvidadoPorId);
        Assert.InRange(
            convite.ExpiraEm,
            antes.AddDays(7).AddSeconds(-1),
            depois.AddDays(7).AddSeconds(1));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SemearAsync_ConviteParaContaExistente_LancaENaoGrava(string sgbd) =>
        await AssertAcessoInvalidoAsync(sgbd, new CenarioAcessos(
            [new AcessoFicticio("rita@exemplo.test", "Administrador")], [new ConviteFicticio("joao@exemplo.test", "Administrador")]));

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SemearAsync_ConviteComPerfilDesconhecido_LancaENaoGrava(string sgbd) =>
        await AssertAcessoInvalidoAsync(sgbd, new CenarioAcessos(
            [new AcessoFicticio("rita@exemplo.test", "Administrador")], [new ConviteFicticio("novo@exemplo.test", "Inexistente")]));

    private async Task AssertAcessoInvalidoAsync(string sgbd, Cenario cenario)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        await MigrarAsync(sgbd, cadeia);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Semeador.SemearAsync(a => Abrir(contentor, cadeia, a), cenario, Catalogo, () => "hash-ficticio", ct));

        await using var leitura = Abrir(contentor, cadeia, new EmpresaActual());
        Assert.Equal(0, await leitura.Set<Empresa>().CountAsync(ct));
        Assert.Equal(0, await leitura.Set<Utilizador>().CountAsync(ct));
    }

    [Fact]
    public async Task SemearAsync_UtilizadoresSemHash_LancaArgumentNull()
    {
        var ct = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => Semeador.SemearAsync(_ => throw new InvalidOperationException("Contexto aberto."), new Demonstracao(), Catalogo, null, ct));
    }

    private static async Task<HttpResponseMessage> EntrarAsync(HostComunidade host, string email) =>
        await host.Cliente.PostAsync(
            new Uri("/v1/seguranca/autenticacao/entrar", UriKind.Relative),
            JsonContent.Create(new PedidoEntrar(email, PalavraPasse), SiGestaoJsonContext.Default.PedidoEntrar),
            TestContext.Current.CancellationToken);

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

    private sealed class CenarioSemAdministrador : Cenario
    {
        public override string Nome => "SemAdministrador";

        public override IReadOnlyList<Empresa> CriarEmpresas() => [new Empresa("Empresa PT, Lda", "PT", "500000001", "Europe/Lisbon")];

        public override IReadOnlyList<UtilizadorFicticio> CriarUtilizadores() => [new UtilizadorFicticio("Rita Consulta", "rita@exemplo.test")];

        public override IReadOnlyList<PerfilFicticio> CriarPerfis(Empresa empresa) => [new PerfilFicticio("Consulta", [])];

        public override IReadOnlyList<AcessoFicticio> CriarAcessos(Empresa empresa) => [new AcessoFicticio("rita@exemplo.test", "Consulta")];
    }

    private sealed class CenarioAcessos(IReadOnlyList<AcessoFicticio> acessos, IReadOnlyList<ConviteFicticio>? convites = null) : Cenario
    {
        public override string Nome => "Acessos";

        public override IReadOnlyList<Empresa> CriarEmpresas() => [new Empresa("Empresa PT, Lda", "PT", "500000001", "Europe/Lisbon")];

        public override IReadOnlyList<UtilizadorFicticio> CriarUtilizadores() =>
            [new UtilizadorFicticio("Rita Gestora", "rita@exemplo.test"), new UtilizadorFicticio("João Operador", "joao@exemplo.test"), new UtilizadorFicticio("João Gestor", "jo\u00e3o@exemplo.test")];

        public override IReadOnlyList<AcessoFicticio> CriarAcessos(Empresa empresa) => acessos;

        public override IReadOnlyList<ConviteFicticio> CriarConvites(Empresa empresa) => convites ?? [];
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
