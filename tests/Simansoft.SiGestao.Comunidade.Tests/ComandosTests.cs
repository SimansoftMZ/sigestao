using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Comunidade.Data;
using Simansoft.SiGestao.Core.Empresas;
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
        Assert.Equal(0, await contexto.Set<Empresa>().CountAsync(ct));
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
