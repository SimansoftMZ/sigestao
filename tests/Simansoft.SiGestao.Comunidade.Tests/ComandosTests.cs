using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Comunidade.Data;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Numeracao;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Comunidade.Tests;

public class ComandosTests(ContentoresSgbd contentores)
{
    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecutarAsync_MigrarBaseVazia_AplicaTodas(string sgbd)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = contentor.NovaBase();
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await Comandos.ExecutarAsync(
            ["migrar", $"--Sgbd={sgbd}", $"--ConnectionStrings:SiGestao={cadeia}"], saida, erro);

        Assert.True(codigo == 0, erro.ToString());
        var opcoes = contentor.Configurar(new DbContextOptionsBuilder<ComunidadeDbContext>(), cadeia);
        await using var contexto = new ComunidadeDbContext(opcoes.Options, new EmpresaActual());
        var migracoes = await contexto.Database.GetAppliedMigrationsAsync(ct);
        using var desenho = new ComunidadeDesignTimeFactory().CreateDbContext([sgbd]);
        Assert.Equal(desenho.Database.GetMigrations(), migracoes);
        Assert.Contains(migracoes, m => m.EndsWith("_FusoEmpresa", StringComparison.Ordinal));
        Assert.Contains(migracoes, m => m.EndsWith("_Numeracao", StringComparison.Ordinal));
        Assert.Equal(0, await contexto.Set<Empresa>().CountAsync(ct));
        Assert.Equal(0, await contexto.Set<Serie>().CountAsync(ct));
        Assert.Equal(0, await contexto.Set<ContadorSerie>().CountAsync(ct));
        Assert.Equal("date", await TipoDaColunaAsync(contexto, "ContadorSerie", "UltimaData", ct));
    }

    private static async Task<string?> TipoDaColunaAsync(DbContext contexto, string tabela, string coluna, CancellationToken ct)
    {
        var ligacao = contexto.Database.GetDbConnection();
        await ligacao.OpenAsync(ct);
        try
        {
            await using var comando = ligacao.CreateCommand();
            comando.CommandText = "SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = '" + tabela + "' AND COLUMN_NAME = '" + coluna + "'";
            return (string?)await comando.ExecuteScalarAsync(ct);
        }
        finally
        {
            await ligacao.CloseAsync();
        }
    }

    [Fact]
    public async Task ExecutarAsync_SgbdInvalido_SaiComErro()
    {
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await Comandos.ExecutarAsync(
            ["migrar", "--Sgbd=Oracle", "--ConnectionStrings:SiGestao=Server=x"], saida, erro);

        Assert.NotEqual(0, codigo);
        Assert.Contains("PostgreSql", erro.ToString());
        Assert.Contains("SqlServer", erro.ToString());
    }

    [Fact]
    public async Task ExecutarAsync_ComandoDesconhecido_SaiComErro()
    {
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await Comandos.ExecutarAsync(["migarr"], saida, erro);

        Assert.NotEqual(0, codigo);
        Assert.Contains("migrar", erro.ToString());
        Assert.Contains("semear", erro.ToString());
    }

    [Fact]
    public async Task ExecutarAsync_SemCadeiaLigacao_SaiComErro()
    {
        using var saida = new StringWriter();
        using var erro = new StringWriter();

        var codigo = await Comandos.ExecutarAsync(
            ["migrar", "--Sgbd=PostgreSql", "--ConnectionStrings:SiGestao="], saida, erro);

        Assert.NotEqual(0, codigo);
        Assert.Contains("ConnectionStrings:SiGestao", erro.ToString());
    }
}
