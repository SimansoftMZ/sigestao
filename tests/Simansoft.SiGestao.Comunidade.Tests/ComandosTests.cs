using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Comunidade.Data;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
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
        Assert.Contains(migracoes, m => m.EndsWith("_Identidade", StringComparison.Ordinal));
        Assert.Equal(0, await contexto.Set<Utilizador>().CountAsync(ct));
        Assert.Equal(0, await contexto.Set<Perfil>().CountAsync(ct));
        Assert.Equal(0, await contexto.Set<PerfilPermissao>().CountAsync(ct));
        Assert.Equal(0, await contexto.Set<Acesso>().CountAsync(ct));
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
    public void RegistarServicos_Host_ResolveNumeradorETimeProvider()
    {
        var servicos = new ServiceCollection();

        Comandos.RegistarServicos(servicos, Sgbd.PostgreSql, "Host=ficticio;Database=x");

        using var fornecedor = servicos.BuildServiceProvider(validateScopes: true);
        using var ambito1 = fornecedor.CreateScope();
        using var ambito2 = fornecedor.CreateScope();
        Assert.Same(TimeProvider.System, ambito1.ServiceProvider.GetRequiredService<TimeProvider>());
        var numerador = ambito1.ServiceProvider.GetRequiredService<Numerador>();
        Assert.Same(numerador, ambito1.ServiceProvider.GetRequiredService<Numerador>());
        Assert.NotSame(numerador, ambito2.ServiceProvider.GetRequiredService<Numerador>());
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
