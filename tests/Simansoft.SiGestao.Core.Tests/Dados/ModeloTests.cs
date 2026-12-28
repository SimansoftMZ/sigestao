using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Numeracao;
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
        await using (var escrita = bd.Abrir(bd.A))
        {
            // O CurrentValue escreve no campo de apoio, sem a validação do nome.
            var gravada = await escrita.Set<Empresa>().AsTracking().SingleAsync(e => e.Id == bd.A, TestContext.Current.CancellationToken);
            escrita.Entry(gravada).Property(e => e.Nome).CurrentValue = "";
            await escrita.SaveChangesAsync(TestContext.Current.CancellationToken);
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
        contexto.AddRange(new Empresa("Repetida 1", "MZ", "400000017", "Africa/Maputo"), new Empresa("Repetida 2", "MZ", "400000017", "Africa/Maputo"));

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Model_EntidadeDeEmpresa_RegistaFiltroChavesETokens(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(null);

        var entidade = contexto.Model.FindEntityType(typeof(RegistoTeste))!;

        Assert.NotNull(entidade.FindDeclaredQueryFilter("Empresa"));
        var chave = Assert.Single(entidade.GetForeignKeys());
        Assert.Equal(typeof(Empresa), chave.PrincipalEntityType.ClrType);
        Assert.Equal("FK_RegistoTeste_Empresa", chave.GetConstraintName());
        Assert.Equal(DeleteBehavior.Restrict, chave.DeleteBehavior);
        var alternativa = Assert.Single(entidade.GetKeys(), k => !k.IsPrimaryKey());
        Assert.Equal(["EmpresaId", "Id"], alternativa.Properties.Select(p => p.Name));
        Assert.Equal("AK_RegistoTeste_Empresa", alternativa.GetName());
        Assert.DoesNotContain(entidade.GetIndexes(), i => i.Properties.Select(p => p.Name).SequenceEqual(["EmpresaId"]));
        Assert.True(entidade.FindProperty("EmpresaId")!.IsConcurrencyToken);
        Assert.True(entidade.FindProperty("Versao")!.IsConcurrencyToken);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Model_ReferenciaDeEmpresa_ConfiguraChavesCompostas(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(null);

        var entidade = contexto.Model.FindEntityType(typeof(LinhaTeste))!;

        var registo = Assert.Single(entidade.GetForeignKeys(), f => f.GetConstraintName() == "FK_LinhaTeste_Registo");
        Assert.Equal(["EmpresaId", "RegistoId"], registo.Properties.Select(p => p.Name));
        Assert.Equal("AK_RegistoTeste_Empresa", registo.PrincipalKey.GetName());
        Assert.True(registo.IsRequired);
        Assert.Equal(DeleteBehavior.Cascade, registo.DeleteBehavior);
        Assert.Equal("IX_LinhaTeste_Registo", entidade.FindIndex(registo.Properties)!.GetDatabaseName());
        var opcional = Assert.Single(entidade.GetForeignKeys(), f => f.GetConstraintName() == "FK_LinhaTeste_RegistoOpcional");
        Assert.Equal(["EmpresaId", "RegistoOpcionalId"], opcional.Properties.Select(p => p.Name));
        Assert.False(opcional.IsRequired);
        Assert.Equal(DeleteBehavior.ClientSetNull, opcional.DeleteBehavior);
        Assert.DoesNotContain(entidade.GetIndexes(), i => i.GetDatabaseName() == "IX_LinhaTeste_RegistoOpcional");
        Assert.Contains(entidade.GetIndexes(), i => i.GetDatabaseName() == "IX_LinhaTeste_Cobertura");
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

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Ler_EmpresasGravadas_DevolveFuso(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var leitura = bd.Abrir(null);

        var empresas = await leitura.Set<Empresa>().AsNoTracking().ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Africa/Maputo", empresas.Single(e => e.Id == bd.A).Fuso);
        Assert.Equal("Europe/Lisbon", empresas.Single(e => e.Id == bd.B).Fuso);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Model_Empresa_FusoObrigatorioCom50Caracteres(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(null);

        var propriedade = contexto.Model.FindEntityType(typeof(Empresa))!.FindProperty("Fuso")!;

        Assert.Equal(50, propriedade.GetMaxLength());
        Assert.False(propriedade.IsNullable);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Model_Serie_IndiceUnicoEmpresaTipoCodigo(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(null);

        var entidade = contexto.Model.FindEntityType(typeof(Serie))!;

        var indice = Assert.Single(entidade.GetIndexes(), i => i.GetDatabaseName() == "IX_Serie_Empresa_Tipo_Codigo");
        Assert.Equal(["EmpresaId", "TipoDocumento", "Codigo"], indice.Properties.Select(p => p.Name));
        Assert.True(indice.IsUnique);
        Assert.Equal(5, entidade.FindProperty("TipoDocumento")!.GetMaxLength());
        Assert.Equal(10, entidade.FindProperty("Codigo")!.GetMaxLength());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Model_ContadorSerie_ReferenciaParaSerieEIndiceQueACobre(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(null);

        var entidade = contexto.Model.FindEntityType(typeof(ContadorSerie))!;

        var serie = Assert.Single(entidade.GetForeignKeys(), f => f.GetConstraintName() == "FK_ContadorSerie_Serie");
        Assert.Equal(["EmpresaId", "SerieId"], serie.Properties.Select(p => p.Name));
        Assert.Equal("AK_Serie_Empresa", serie.PrincipalKey.GetName());
        Assert.Equal(DeleteBehavior.Restrict, serie.DeleteBehavior);
        Assert.Equal("Contadores", serie.PrincipalToDependent!.Name);
        var indice = Assert.Single(entidade.GetIndexes(), i => i.GetDatabaseName() == "IX_ContadorSerie_Serie_Ano");
        Assert.Equal(["EmpresaId", "SerieId", "Ano"], indice.Properties.Select(p => p.Name));
        Assert.True(indice.IsUnique);
        Assert.DoesNotContain(entidade.GetIndexes(), i => i.GetDatabaseName() == "IX_ContadorSerie_Serie");
    }
}
