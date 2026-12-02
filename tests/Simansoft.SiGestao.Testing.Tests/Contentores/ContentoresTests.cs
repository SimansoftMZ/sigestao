using System.Runtime.InteropServices;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Testing.Tests.Contentores;

public class ContentoresTests(ContentoresSgbd contentores)
{
    public class Item
    {
        public Guid Id { get; set; }
    }

    private sealed class MinimoContext(DbContextOptions<MinimoContext> opcoes) : DbContext(opcoes)
    {
        public DbSet<Item> Itens => Set<Item>();
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NovaBase_Sgbd_CriaBaseNoMotorEsperado(string sgbd)
    {
        var contentor = await contentores.ObterAsync(sgbd, TestContext.Current.CancellationToken);
        var opcoes = contentor.Configurar(new DbContextOptionsBuilder<MinimoContext>(), contentor.NovaBase());
        await using var contexto = new MinimoContext(opcoes.Options);

        await contexto.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);

        Assert.True(await contexto.Database.CanConnectAsync(TestContext.Current.CancellationToken));
        var externo = sgbd == ContentoresSgbd.SqlServer
            && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ContentoresSgbd.VariavelSqlServer));
        if (externo)
        {
            return;
        }

        var arm64 = RuntimeInformation.OSArchitecture == Architecture.Arm64;
        var prefixo = sgbd == ContentoresSgbd.PostgreSql ? "19" : arm64 ? "15." : "17.";
        await contexto.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);
        Assert.StartsWith(prefixo, contexto.Database.GetDbConnection().ServerVersion);
    }

    [Fact]
    public async Task ObterAsync_SqlServerExterno_UsaInstanciaSemContentor()
    {
        await using var externos = new ContentoresSgbd("Server=instancia-externa;Integrated Security=true");

        var contentor = await externos.ObterAsync(ContentoresSgbd.SqlServer, TestContext.Current.CancellationToken);
        var primeira = new SqlConnectionStringBuilder(contentor.NovaBase());
        var segunda = new SqlConnectionStringBuilder(contentor.NovaBase());

        Assert.Equal(ContentoresSgbd.SqlServer, contentor.Sgbd);
        Assert.Equal("instancia-externa", primeira.DataSource);
        Assert.Equal("instancia-externa", segunda.DataSource);
        Assert.True(primeira.IntegratedSecurity);
        Assert.True(segunda.IntegratedSecurity);
        Assert.StartsWith("t", primeira.InitialCatalog);
        Assert.StartsWith("t", segunda.InitialCatalog);
        Assert.NotEqual(primeira.InitialCatalog, segunda.InitialCatalog);
    }

    [Fact]
    public async Task ObterAsync_SgbdDesconhecido_LancaArgumentException()
    {
        await using var novos = new ContentoresSgbd();
        Task<ContentorSgbd>? tarefa = null;

        Assert.Throws<ArgumentException>(() =>
        {
            tarefa = novos.ObterAsync("Oracle", TestContext.Current.CancellationToken);
        });

        Assert.Null(tarefa);
    }
}
