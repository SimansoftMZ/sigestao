using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Testing.Contentores;
using Simansoft.SiGestao.Testing.Dados;

namespace Simansoft.SiGestao.Core.Tests.Dados;

public class ModeloTests(ContentoresSgbd contentores)
{
    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Ler_DateTimeEmUtc_DevolveKindUtc(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var momento = new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc);
        await using (var escrita = bd.Abrir(bd.A))
        {
            escrita.Add(new RegistoTeste { Momento = momento, MomentoOpcional = momento });
            await escrita.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var lido = Assert.Single(await bd.LerTodosAsync());

        Assert.Equal(DateTimeKind.Utc, lido.Momento.Kind);
        Assert.Equal(DateTimeKind.Utc, lido.MomentoOpcional!.Value.Kind);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Ler_DateTimeComTicks_DevolveValorAoMicrossegundo(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var truncado = new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc).AddTicks(10 * 123_456);
        await using (var escrita = bd.Abrir(bd.A))
        {
            escrita.Add(new RegistoTeste { Momento = truncado.AddTicks(9), MomentoOpcional = truncado.AddTicks(9) });
            await escrita.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var lido = Assert.Single(await bd.LerTodosAsync());

        Assert.Equal(truncado, lido.Momento);
        Assert.Equal(truncado, lido.MomentoOpcional);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Ler_EmpresaQueOConstrutorRecusaria_Materializa(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using (var escrita = bd.Abrir(null))
        {
            await escrita.Set<Empresa>().Where(e => e.Id == bd.A)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.Nome, ""), TestContext.Current.CancellationToken);
        }

        await using var leitura = bd.Abrir(null);
        var empresa = await leitura.Set<Empresa>().SingleAsync(e => e.Id == bd.A, TestContext.Current.CancellationToken);

        Assert.Equal("", empresa.Nome);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_PaisENumeroFiscalRepetidos_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(null);
        contexto.AddRange(new Empresa("Repetida 1", "MZ", "400000017"), new Empresa("Repetida 2", "MZ", "400000017"));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Model_EntidadeDeEmpresa_RegistaFiltroChaveIndiceETokens(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(null);

        var entidade = contexto.Model.FindEntityType(typeof(RegistoTeste))!;

        Assert.NotNull(entidade.FindDeclaredQueryFilter("Empresa"));
        var chave = Assert.Single(entidade.GetForeignKeys());
        Assert.Equal(typeof(Empresa), chave.PrincipalEntityType.ClrType);
        Assert.Equal("FK_RegistoTeste_Empresa", chave.GetConstraintName());
        Assert.Equal(DeleteBehavior.Restrict, chave.DeleteBehavior);
        var indice = Assert.Single(entidade.GetIndexes(), i => i.Properties.Select(p => p.Name).SequenceEqual(["EmpresaId"]));
        Assert.Equal("IX_RegistoTeste_Empresa", indice.GetDatabaseName());
        Assert.True(entidade.FindProperty("EmpresaId")!.IsConcurrencyToken);
        Assert.True(entidade.FindProperty("Versao")!.IsConcurrencyToken);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Verificar_ModeloDoContextoTeste_SemViolacoes(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(null);

        var violacoes = VerificadorModelo.Verificar(contexto.GetService<IDesignTimeModel>().Model);

        Assert.Empty(violacoes);
    }
}
