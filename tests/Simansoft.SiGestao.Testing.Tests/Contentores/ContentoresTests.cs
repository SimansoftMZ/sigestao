using System.Runtime.InteropServices;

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
        var arm64 = RuntimeInformation.OSArchitecture == Architecture.Arm64;
        var prefixo = sgbd == ContentoresSgbd.PostgreSql ? "19" : arm64 ? "15." : "17.";
        await contexto.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);
        Assert.StartsWith(prefixo, contexto.Database.GetDbConnection().ServerVersion);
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
