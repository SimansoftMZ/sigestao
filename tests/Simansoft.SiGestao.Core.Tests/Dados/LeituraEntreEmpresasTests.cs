using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Dados;

public class LeituraEntreEmpresasTests(ContentoresSgbd contentores)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<BaseTeste> PrepararAsync(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await bd.GravarAsync(bd.A, 1);
        await bd.GravarAsync(bd.B, 2);
        return bd;
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Consultar_IgnorandoFiltroComAsNoTracking_LeTodasSemTracking(string sgbd)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);

        var registos = await contexto.Set<RegistoTeste>()
            .IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa]).AsNoTracking().ToListAsync(Ct);

        Assert.Equal(3, registos.Count);
        Assert.Empty(contexto.ChangeTracker.Entries());
    }

    /// <summary>0: sem nomes; 1: com o filtro «Empresa»; 2: com o filtro e AsNoTracking().AsTracking().</summary>
    public static IEnumerable<TheoryDataRow<string, int>> VariantesComTracking => Sgbds.Com(0, 1, 2);

    [Theory]
    [MemberData(nameof(VariantesComTracking))]
    public async Task Consultar_IgnorandoFiltroComTracking_Lanca(string sgbd, int variante)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var consulta = variante switch
        {
            0 => contexto.Set<RegistoTeste>().IgnoreQueryFilters(),
            1 => contexto.Set<RegistoTeste>().IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa]),
            _ => contexto.Set<RegistoTeste>().IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa])
                .AsNoTracking().AsTracking(),
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => consulta.ToListAsync(Ct));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Consultar_RaizSemFiltroComTracking_Lanca(string sgbd)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var consulta = contexto.Set<Empresa>().IgnoreQueryFilters()
            .SelectMany(e => contexto.Set<RegistoTeste>().Where(r => r.EmpresaId == e.Id));

        await Assert.ThrowsAsync<InvalidOperationException>(() => consulta.ToListAsync(Ct));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Consultar_IgnorandoOutroFiltroComTracking_DevolveSoEmpresaActiva(string sgbd)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);

        var registos = await contexto.Set<RegistoTeste>().IgnoreQueryFilters(["Outro"]).ToListAsync(Ct);

        Assert.Single(registos);
    }
}
