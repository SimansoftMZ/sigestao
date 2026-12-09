using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

using Simansoft.SiGestao.Core.Numeracao;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Testing;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Numeracao;

public class NumeradorTests(ContentoresSgbd contentores)
{
    internal const string SemTransaccao = "Numerar exige uma transacção activa.";
    internal const string Pendentes = "Numerar exige um contexto sem alterações pendentes: numere antes de adicionar o documento.";
    internal const string SemEmpresa = "Não há empresa activa para numerar.";
    internal const string SerieInexistente = "A série não existe na empresa activa.";
    internal const string DataAnterior = "A data do documento não pode ser anterior à do último documento da série.";
    internal const string DataFutura = "A data do documento não pode ser posterior ao dia actual da empresa.";
    internal const string AnoAnterior = "A data do documento não pode ser de um ano anterior ao do primeiro contador da série.";

    internal const string SerieEsgotada = "A série esgotou os números do ano do documento.";

    internal static readonly DateTimeOffset Agora = new(2026, 7, 15, 10, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly Continuacao = new(2026, 6, 30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static async Task<Serie> GravarSerieAsync(BaseTeste bd, Guid empresa, string codigo = "A", bool continuacao = false, int ultimoNumero = 1234)
    {
        var serie = continuacao ? new Serie("FT", codigo, ultimoNumero, Continuacao) : new Serie("FT", codigo);
        await using var contexto = bd.Abrir(empresa);
        contexto.Add(serie);
        await contexto.SaveChangesAsync(Ct);
        return serie;
    }

    internal static async Task<List<ContadorSerie>> LerContadoresAsync(BaseTeste bd)
    {
        await using var contexto = bd.Abrir(null);
        return await contexto.Set<ContadorSerie>().IgnoreQueryFilters().AsNoTracking().OrderBy(c => c.Ano)
            .ToListAsync(Ct);
    }

    internal static async Task<Serie> LerSerieAsync(BaseTeste bd, Guid id)
    {
        await using var contexto = bd.Abrir(null);
        return await contexto.Set<Serie>().IgnoreQueryFilters().AsNoTracking().SingleAsync(s => s.Id == id, Ct);
    }

    internal static Task<NumeroDocumento> NumerarAsync(
        ContextoTeste contexto, Guid serieId, DateOnly data, DateTimeOffset? agora = null, CancellationToken? ct = null) =>
        new Numerador(new RelogioFixo(agora ?? Agora)).NumerarAsync(contexto, serieId, data, ct ?? Ct);

    // Numera numa transacção própria, com commit.
    private static async Task<NumeroDocumento> NumerarEConfirmarAsync(
        BaseTeste bd, Guid empresa, Guid serieId, DateOnly data, DateTimeOffset? agora = null)
    {
        await using var contexto = bd.Abrir(empresa);
        await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);
        var numero = await NumerarAsync(contexto, serieId, data, agora);
        await transaccao.CommitAsync(Ct);
        return numero;
    }

    // Numera numa transacção que se desfaz no fim e devolve a recusa.
    private static async Task<TEx> NumerarRecusadoAsync<TEx>(
        BaseTeste bd, Guid? empresa, Guid serieId, DateOnly data, DateTimeOffset? agora = null)
        where TEx : Exception
    {
        await using var contexto = bd.Abrir(empresa);
        await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);
        return await Assert.ThrowsAsync<TEx>(() => NumerarAsync(contexto, serieId, data, agora));
    }

    private static void AssertArgumento(ArgumentException ex, string parametro, string mensagem)
    {
        Assert.Equal(parametro, ex.ParamName);
        Assert.StartsWith(mensagem, ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_SerieSemContador_CriaContadorCom1(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A);
        var data = new DateOnly(2026, 7, 1);

        var numero = await NumerarEConfirmarAsync(bd, bd.A, serie.Id, data);

        Assert.Equal("FT A2026/1", numero.ToString());
        var contador = Assert.Single(await LerContadoresAsync(bd));
        Assert.Equal((2026, 1, data, 1), (contador.Ano, contador.UltimoNumero, contador.UltimaData, contador.Versao));
        Assert.Equal(2, (await LerSerieAsync(bd, serie.Id)).Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_DuasNumeracoes_ContadorComUltimoNumeroDataEVersao(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A);

        var primeiro = await NumerarEConfirmarAsync(bd, bd.A, serie.Id, new DateOnly(2026, 7, 1));
        var segundo = await NumerarEConfirmarAsync(bd, bd.A, serie.Id, new DateOnly(2026, 7, 2));

        Assert.Equal((1, 2), (primeiro.Numero, segundo.Numero));
        var contador = Assert.Single(await LerContadoresAsync(bd));
        Assert.Equal(
            (2026, 2, new DateOnly(2026, 7, 2), 2),
            (contador.Ano, contador.UltimoNumero, contador.UltimaData, contador.Versao));
        Assert.Equal(3, (await LerSerieAsync(bd, serie.Id)).Versao);
    }

    // As convenções pedem um documento por transacção, mas o Numerador aceita a segunda numeração.
    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_DuasNumeracoesNaMesmaTransaccao_DevolveNumerosSeguidos(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A);
        await using (var contexto = bd.Abrir(bd.A))
        {
            await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);
            var primeiro = await NumerarAsync(contexto, serie.Id, new DateOnly(2026, 7, 1));
            var segundo = await NumerarAsync(contexto, serie.Id, new DateOnly(2026, 7, 2));
            await transaccao.CommitAsync(Ct);

            Assert.Equal((1, 2), (primeiro.Numero, segundo.Numero));
        }

        var contador = Assert.Single(await LerContadoresAsync(bd));
        Assert.Equal(
            (2026, 2, new DateOnly(2026, 7, 2), 2),
            (contador.Ano, contador.UltimoNumero, contador.UltimaData, contador.Versao));
        Assert.Equal(3, (await LerSerieAsync(bd, serie.Id)).Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_DuasSeriesNaMesmaTransaccao_CadaSerieAvancaOSeuContador(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serieA = await GravarSerieAsync(bd, bd.A, continuacao: true);
        var serieB = await GravarSerieAsync(bd, bd.A, codigo: "B");
        var data = new DateOnly(2026, 7, 1);
        await using (var contexto = bd.Abrir(bd.A))
        {
            await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);
            var deA = await NumerarAsync(contexto, serieA.Id, data);
            var deB = await NumerarAsync(contexto, serieB.Id, data);
            await transaccao.CommitAsync(Ct);

            Assert.Equal(("FT A2026/1235", "FT B2026/1"), (deA.ToString(), deB.ToString()));
        }

        var contadores = (await LerContadoresAsync(bd)).ToDictionary(c => c.SerieId, c => c.UltimoNumero);
        Assert.Equal(2, contadores.Count);
        Assert.Equal((1235, 1), (contadores[serieA.Id], contadores[serieB.Id]));
        Assert.Equal(2, (await LerSerieAsync(bd, serieA.Id)).Versao);
        Assert.Equal(2, (await LerSerieAsync(bd, serieB.Id)).Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_Continuacao1234_Devolve1235(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A, continuacao: true);

        var numero = await NumerarEConfirmarAsync(bd, bd.A, serie.Id, new DateOnly(2026, 7, 1));

        Assert.Equal("FT A2026/1235", numero.ToString());
        var contador = Assert.Single(await LerContadoresAsync(bd));
        Assert.Equal(2, contador.Versao);
    }

    // Um módulo pode seguir a série, com os contadores carregados, no contexto em que numera.
    // Os contadores largados ficam na colecção Contadores da série seguida, mas o contexto já não os segue nem os grava.
    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_SerieSeguidaComContadoresCarregados_GravaSoOContadorNumerado(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A, continuacao: true);

        await using (var contexto = bd.Abrir(bd.A))
        {
            var seguida = await contexto.Set<Serie>().AsTracking().Include(s => s.Contadores)
                .SingleAsync(s => s.Id == serie.Id, Ct);
            await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);

            var primeiro = await NumerarAsync(contexto, serie.Id, Continuacao);
            var segundo = await NumerarAsync(contexto, serie.Id, Continuacao);
            // O SaveChanges do módulo, depois de numerar.
            await contexto.SaveChangesAsync(Ct);
            await transaccao.CommitAsync(Ct);

            Assert.Equal((1235, 1236), (primeiro.Numero, segundo.Numero));
            var seguido = Assert.Single(contexto.ChangeTracker.Entries<ContadorSerie>());
            Assert.Equal((1236, EntityState.Unchanged), (seguido.Entity.UltimoNumero, seguido.State));
            Assert.Contains(seguido.Entity, seguida.Contadores);
        }

        var contador = Assert.Single(await LerContadoresAsync(bd));
        Assert.Equal((1236, 3), (contador.UltimoNumero, contador.Versao));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_SerieSeguidaDepoisDeRecusa_NumeraNaTransaccaoSeguinte(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A, continuacao: true);

        await using (var contexto = bd.Abrir(bd.A))
        {
            await contexto.Set<Serie>().AsTracking().Include(s => s.Contadores).SingleAsync(s => s.Id == serie.Id, Ct);
            await using (var recusada = await contexto.Database.BeginTransactionAsync(Ct))
            {
                await Assert.ThrowsAsync<ArgumentException>(() => NumerarAsync(contexto, serie.Id, new DateOnly(2026, 6, 29)));
                await recusada.RollbackAsync(Ct);
            }

            await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);
            var numero = await NumerarAsync(contexto, serie.Id, Continuacao);
            await contexto.SaveChangesAsync(Ct);
            await transaccao.CommitAsync(Ct);

            Assert.Equal(1235, numero.Numero);
            var seguido = Assert.Single(contexto.ChangeTracker.Entries<ContadorSerie>());
            Assert.Equal((1235, EntityState.Unchanged), (seguido.Entity.UltimoNumero, seguido.State));
        }

        var contador = Assert.Single(await LerContadoresAsync(bd));
        Assert.Equal((1235, 2), (contador.UltimoNumero, contador.Versao));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_RollbackENovaTransaccaoNoMesmoContexto_DevolveMesmoNumero(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A, continuacao: true);
        var data = new DateOnly(2026, 7, 1);
        await using (var contexto = bd.Abrir(bd.A))
        {
            await using (var primeira = await contexto.Database.BeginTransactionAsync(Ct))
            {
                Assert.Equal(1235, (await NumerarAsync(contexto, serie.Id, data)).Numero);
                await primeira.RollbackAsync(Ct);
            }

            await using var segunda = await contexto.Database.BeginTransactionAsync(Ct);
            Assert.Equal(1235, (await NumerarAsync(contexto, serie.Id, data)).Numero);
            await segunda.CommitAsync(Ct);
        }

        var contador = Assert.Single(await LerContadoresAsync(bd));
        Assert.Equal((1235, 2), (contador.UltimoNumero, contador.Versao));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_GravacaoFalha_LargaContadorEDeixaPassarExcepcao(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A, continuacao: true);
        var data = new DateOnly(2026, 7, 1);
        await using var contexto = bd.Abrir(bd.A, new FalhaNaGravacao());
        await using (var primeira = await contexto.Database.BeginTransactionAsync(Ct))
        {
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => NumerarAsync(contexto, serie.Id, data));

            Assert.Equal(FalhaNaGravacao.Mensagem, ex.Message);
            Assert.False(contexto.ChangeTracker.HasChanges());
            Assert.Empty(contexto.ChangeTracker.Entries<ContadorSerie>());
            await primeira.RollbackAsync(Ct);
        }

        await using var segunda = await contexto.Database.BeginTransactionAsync(Ct);
        Assert.Equal(1235, (await NumerarAsync(contexto, serie.Id, data)).Numero);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_PrimeiroDocumentoDoAnoNovo_RecomecaEm1EAnoAnteriorContinua(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A, continuacao: true);
        var agora = new DateTimeOffset(2027, 1, 15, 10, 0, 0, TimeSpan.Zero);

        var novo = await NumerarEConfirmarAsync(bd, bd.A, serie.Id, new DateOnly(2027, 1, 10), agora);
        var anterior = await NumerarEConfirmarAsync(bd, bd.A, serie.Id, new DateOnly(2026, 12, 31), agora);

        Assert.Equal("FT A2027/1", novo.ToString());
        Assert.Equal("FT A2026/1235", anterior.ToString());
        var contadores = await LerContadoresAsync(bd);
        Assert.Equal(new[] { (2026, 1235), (2027, 1) }, contadores.Select(c => (c.Ano, c.UltimoNumero)).ToArray());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_DataIgualAUltima_Aceita(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A, continuacao: true);

        var numero = await NumerarEConfirmarAsync(bd, bd.A, serie.Id, Continuacao);

        Assert.Equal(1235, numero.Numero);
        Assert.Equal(Continuacao, Assert.Single(await LerContadoresAsync(bd)).UltimaData);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_DataAnteriorAUltima_LancaArgumentException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A, continuacao: true);

        await using (var contexto = bd.Abrir(bd.A))
        await using (await contexto.Database.BeginTransactionAsync(Ct))
        {
            var ex = await Assert.ThrowsAsync<ArgumentException>(
                () => NumerarAsync(contexto, serie.Id, new DateOnly(2026, 6, 29)));

            AssertArgumento(ex, "data", DataAnterior);
            Assert.Empty(contexto.ChangeTracker.Entries<ContadorSerie>());
        }

        var contador = Assert.Single(await LerContadoresAsync(bd));
        Assert.Equal((1234, Continuacao, 1), (contador.UltimoNumero, contador.UltimaData, contador.Versao));
        Assert.Equal(1, (await LerSerieAsync(bd, serie.Id)).Versao);
    }

    // A continuação só cobre o ano da última data: os anos anteriores podem ter números do software anterior.
    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_AnoAnteriorAoPrimeiroContador_LancaArgumentException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A, continuacao: true);
        var agora = new DateTimeOffset(2028, 1, 15, 10, 0, 0, TimeSpan.Zero);
        await NumerarEConfirmarAsync(bd, bd.A, serie.Id, new DateOnly(2028, 1, 10), agora);

        // Um ano sem contador, posterior ao primeiro, continua a começar em 1.
        var intermedio = await NumerarEConfirmarAsync(bd, bd.A, serie.Id, new DateOnly(2027, 12, 31), agora);

        await using (var contexto = bd.Abrir(bd.A))
        await using (await contexto.Database.BeginTransactionAsync(Ct))
        {
            var ex = await Assert.ThrowsAsync<ArgumentException>(
                () => NumerarAsync(contexto, serie.Id, new DateOnly(2025, 12, 31), agora));

            AssertArgumento(ex, "data", AnoAnterior);
            Assert.Empty(contexto.ChangeTracker.Entries<ContadorSerie>());
        }

        Assert.Equal("FT A2027/1", intermedio.ToString());
        var contadores = await LerContadoresAsync(bd);
        Assert.Equal(new[] { (2026, 1234), (2027, 1), (2028, 1) }, contadores.Select(c => (c.Ano, c.UltimoNumero)).ToArray());
    }

    // Uma série sem continuação pode usar o código de uma série que o software anterior numerou até ao ano passado.
    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_SerieSemContinuacaoEAnoAnteriorAoPrimeiroDocumento_LancaArgumentException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A);
        var agora = new DateTimeOffset(2028, 1, 15, 10, 0, 0, TimeSpan.Zero);
        await NumerarEConfirmarAsync(bd, bd.A, serie.Id, new DateOnly(2028, 1, 2), agora);

        var ex = await NumerarRecusadoAsync<ArgumentException>(bd, bd.A, serie.Id, new DateOnly(2027, 12, 31), agora);

        AssertArgumento(ex, "data", AnoAnterior);
        Assert.Equal(2028, Assert.Single(await LerContadoresAsync(bd)).Ano);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_ContadorEsgotado_LancaInvalidOperationException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A, continuacao: true, ultimoNumero: int.MaxValue);

        await using (var contexto = bd.Abrir(bd.A))
        await using (await contexto.Database.BeginTransactionAsync(Ct))
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => NumerarAsync(contexto, serie.Id, Continuacao));

            Assert.Equal(SerieEsgotada, ex.Message);
            Assert.Empty(contexto.ChangeTracker.Entries<ContadorSerie>());
        }

        var contador = Assert.Single(await LerContadoresAsync(bd));
        Assert.Equal((int.MaxValue, Continuacao, 1), (contador.UltimoNumero, contador.UltimaData, contador.Versao));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_PrimeiroDeJaneiroNaViragemEmMaputo_Aceita(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A);
        var viragem = new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero);

        var numero = await NumerarEConfirmarAsync(bd, bd.A, serie.Id, new DateOnly(2027, 1, 1), viragem);

        Assert.Equal("FT A2027/1", numero.ToString());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_DataPosteriorAoDiaLocal_LancaArgumentException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A);
        var viragem = new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero);

        var ex = await NumerarRecusadoAsync<ArgumentException>(bd, bd.A, serie.Id, new DateOnly(2027, 1, 2), viragem);

        AssertArgumento(ex, "data", DataFutura);
        Assert.Empty(await LerContadoresAsync(bd));
    }

    // Uma data futura nunca pode numerar: recusa-se antes do bloqueio, para as outras transacções não esperarem.
    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_DataPosteriorAoDiaLocal_NaoBloqueiaASerie(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A);
        await using var contexto = bd.Abrir(bd.A);
        await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => NumerarAsync(contexto, serie.Id, new DateOnly(2026, 7, 16)));

        AssertArgumento(ex, "data", DataFutura);
        // O bloqueio é o UPDATE da Versao: sem ele, a transacção continua a ver a Versao 1.
        Assert.Equal(1, (await contexto.Set<Serie>().AsNoTracking().SingleAsync(s => s.Id == serie.Id, Ct)).Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_PrimeiroDeJaneiroEmLisboa_LancaArgumentException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.B);
        var viragem = new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero);

        var ex = await NumerarRecusadoAsync<ArgumentException>(bd, bd.B, serie.Id, new DateOnly(2027, 1, 1), viragem);

        AssertArgumento(ex, "data", DataFutura);
        Assert.Empty(await LerContadoresAsync(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_SemTransaccao_LancaInvalidOperationException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A);
        await using var contexto = bd.Abrir(bd.A);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => NumerarAsync(contexto, serie.Id, new DateOnly(2026, 7, 1)));

        Assert.Equal(SemTransaccao, ex.Message);
        Assert.Equal(1, (await LerSerieAsync(bd, serie.Id)).Versao);
    }

    public static IEnumerable<TheoryDataRow<string, EntityState>> EstadosPendentes =>
        Sgbds.Com(EntityState.Added, EntityState.Modified, EntityState.Deleted);

    [Theory]
    [MemberData(nameof(EstadosPendentes))]
    public async Task NumerarAsync_AlteracoesPendentes_LancaInvalidOperationException(string sgbd, EntityState estado)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A);
        var registo = Assert.Single(await bd.GravarAsync(bd.A, 1));
        await using (var contexto = bd.Abrir(bd.A))
        {
            await using var transaccao = await contexto.Database.BeginTransactionAsync(Ct);
            switch (estado)
            {
                case EntityState.Added:
                    contexto.Add(new RegistoTeste());
                    break;
                case EntityState.Modified:
                    (await contexto.Set<RegistoTeste>().SingleAsync(Ct)).Descricao = "mudada";
                    break;
                default:
                    contexto.Remove(await contexto.Set<RegistoTeste>().SingleAsync(Ct));
                    break;
            }

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => NumerarAsync(contexto, serie.Id, new DateOnly(2026, 7, 1)));

            Assert.Equal(Pendentes, ex.Message);
        }

        var lido = Assert.Single(await bd.LerTodosAsync());
        Assert.Equal((registo.Id, "teste"), (lido.Id, lido.Descricao));
        Assert.Equal(1, (await LerSerieAsync(bd, serie.Id)).Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_SemEmpresaActiva_LancaInvalidOperationException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var serie = await GravarSerieAsync(bd, bd.A);

        var ex = await NumerarRecusadoAsync<InvalidOperationException>(bd, null, serie.Id, new DateOnly(2026, 7, 1));

        Assert.Equal(SemEmpresa, ex.Message);
        Assert.Equal(1, (await LerSerieAsync(bd, serie.Id)).Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_SerieDeOutraEmpresa_LancaArgumentException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var deB = await GravarSerieAsync(bd, bd.B);

        var ex = await NumerarRecusadoAsync<ArgumentException>(bd, bd.A, deB.Id, new DateOnly(2026, 7, 1));

        AssertArgumento(ex, "serieId", SerieInexistente);
        Assert.Equal(1, (await LerSerieAsync(bd, deB.Id)).Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NumerarAsync_SerieInexistente_LancaArgumentException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);

        var ex = await NumerarRecusadoAsync<ArgumentException>(bd, bd.A, Guid.CreateVersion7(), new DateOnly(2026, 7, 1));

        AssertArgumento(ex, "serieId", SerieInexistente);
    }

    // Lança no primeiro SaveChanges e deixa passar os seguintes.
    private sealed class FalhaNaGravacao : SaveChangesInterceptor
    {
        internal const string Mensagem = "Falha simulada na gravação.";

        private int _primeira = 1;

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref _primeira, 0) == 1)
            {
                throw new DbUpdateException(Mensagem);
            }

            return ValueTask.FromResult(result);
        }
    }
}
