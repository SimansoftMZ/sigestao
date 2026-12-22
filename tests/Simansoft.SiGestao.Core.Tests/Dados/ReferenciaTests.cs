using System.Data.Common;

using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Dados;

public class ReferenciaTests(ContentoresSgbd contentores)
{
    private static async Task<List<LinhaTeste>> LerLinhasAsync(BaseTeste bd)
    {
        await using var contexto = bd.Abrir(null);
        return await contexto.Set<LinhaTeste>().IgnoreQueryFilters().AsNoTracking()
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<List<RegistoTeste>> LerRegistosAsync(BaseTeste bd) => await bd.LerTodosAsync();

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_ReferenciaDeOutraEmpresa_LancaDbUpdateException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var deB = (await bd.GravarAsync(bd.B, 1))[0];
        await using var contexto = bd.Abrir(bd.A);
        contexto.Add(new LinhaTeste { RegistoId = deB.Id });

        await Assert.ThrowsAsync<DbUpdateException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Empty(await LerLinhasAsync(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecuteUpdate_ReferenciaDeOutraEmpresa_LancaDbException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var deA = (await bd.GravarAsync(bd.A, 1))[0];
        var deB = (await bd.GravarAsync(bd.B, 1))[0];
        await using (var escrita = bd.Abrir(bd.A))
        {
            escrita.Add(new RegistoFora { RegistoId = deA.Id });
            await escrita.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var contexto = bd.Abrir(bd.A);
        Guid? idB = deB.Id;
        await Assert.ThrowsAnyAsync<DbException>(() => contexto.Set<RegistoFora>()
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.RegistoId, idB), TestContext.Current.CancellationToken));

        var gravado = await contexto.Set<RegistoFora>().AsNoTracking().SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(deA.Id, gravado.RegistoId);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_MesmaEmpresaEOpcionalNula_Grava(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var deA = (await bd.GravarAsync(bd.A, 1))[0];
        await using (var contexto = bd.Abrir(bd.A))
        {
            contexto.Add(new LinhaTeste { RegistoId = deA.Id, RegistoOpcionalId = null });
            await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var linha = Assert.Single(await LerLinhasAsync(bd));

        Assert.Equal(deA.Id, linha.RegistoId);
        Assert.Null(linha.RegistoOpcionalId);
        Assert.Equal(bd.A, linha.EmpresaId);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_NavegacaoParaOutraEmpresa_LancaInvalidOperationException(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await bd.GravarAsync(bd.B, 1);
        RegistoTeste deB;
        await using (var leitura = bd.Abrir(bd.B))
        {
            deB = await leitura.Set<RegistoTeste>().AsNoTracking().SingleAsync(TestContext.Current.CancellationToken);
        }

        await using var contexto = bd.Abrir(bd.A);
        contexto.Attach(deB);
        contexto.Add(new LinhaTeste { Registo = deB });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.DoesNotContain(deB.Id.ToString(), ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(await LerLinhasAsync(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_NovasLigadasPelaNavegacao_GravamNaEmpresaActiva(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var registo = new RegistoTeste();
        var linha = new LinhaTeste { Registo = registo };
        contexto.Add(linha);

        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(bd.A, registo.EmpresaId);
        Assert.Equal(bd.A, linha.EmpresaId);
        Assert.Equal(registo.Id, linha.RegistoId);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_GravadaLigadaANovaPelaNavegacao_GravaNaEmpresaActiva(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var deA = (await bd.GravarAsync(bd.A, 1))[0];
        await using (var escrita = bd.Abrir(bd.A))
        {
            escrita.Add(new LinhaTeste { RegistoId = deA.Id });
            await escrita.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var contexto = bd.Abrir(bd.A);
        var linha = await contexto.Set<LinhaTeste>().SingleAsync(TestContext.Current.CancellationToken);
        var registo = new RegistoTeste();
        contexto.Add(registo);
        linha.Registo = registo;

        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(bd.A, registo.EmpresaId);
        Assert.Equal(registo.Id, Assert.Single(await LerLinhasAsync(bd)).RegistoId);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_ReferidaApagadaComDependentesCarregados_PoeReferenciaANulo(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var registos = await bd.GravarAsync(bd.A, 2);
        var (r1, r2) = (registos[0], registos[1]);
        await using (var escrita = bd.Abrir(bd.A))
        {
            escrita.Add(new LinhaTeste { RegistoId = r1.Id, RegistoOpcionalId = r2.Id });
            await escrita.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var contexto = bd.Abrir(bd.A))
        {
            var ct = TestContext.Current.CancellationToken;
            var segundo = await contexto.Set<RegistoTeste>().SingleAsync(r => r.Id == r2.Id, ct);
            await contexto.Set<LinhaTeste>().SingleAsync(ct);
            contexto.Remove(segundo);
            await contexto.SaveChangesAsync(ct);
        }

        Assert.DoesNotContain(await LerRegistosAsync(bd), r => r.Id == r2.Id);
        var linha = Assert.Single(await LerLinhasAsync(bd));
        Assert.Null(linha.RegistoOpcionalId);
        Assert.Equal(bd.A, linha.EmpresaId);
        Assert.Equal(r1.Id, linha.RegistoId);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_ReferidaApagadaSemDependentesCarregados_ApagaEmCascata(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var r = (await bd.GravarAsync(bd.A, 1))[0];
        await using (var escrita = bd.Abrir(bd.A))
        {
            escrita.Add(new LinhaTeste { RegistoId = r.Id });
            await escrita.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var contexto = bd.Abrir(bd.A))
        {
            var ct = TestContext.Current.CancellationToken;
            contexto.Remove(await contexto.Set<RegistoTeste>().SingleAsync(ct));
            await contexto.SaveChangesAsync(ct);
        }

        Assert.Empty(await LerRegistosAsync(bd));
        Assert.Empty(await LerLinhasAsync(bd));
    }
}
