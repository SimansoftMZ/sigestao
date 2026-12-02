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

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Consultar_IgnorandoFiltroComIdentityResolution_LeTodasSemTracking(string sgbd)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);

        var registos = await contexto.Set<RegistoTeste>()
            .IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa]).AsNoTrackingWithIdentityResolution().ToListAsync(Ct);

        Assert.Equal(3, registos.Count);
        Assert.Empty(contexto.ChangeTracker.Entries());
    }

    /// <summary>
    /// 0: sem nomes; 1: com o filtro «Empresa»; 2: com o filtro e AsNoTracking().AsTracking();
    /// 3: com o filtro e AsTracking(TrackAll); 4: com o filtro, sem operador, com o contexto em NoTracking.
    /// </summary>
    public static IEnumerable<TheoryDataRow<string, int>> VariantesComTracking => Sgbds.Com(0, 1, 2, 3, 4);

    [Theory]
    [MemberData(nameof(VariantesComTracking))]
    public async Task Consultar_IgnorandoFiltroComTracking_Lanca(string sgbd, int variante)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);
        if (variante == 4)
        {
            contexto.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        }

        var consulta = variante switch
        {
            0 => contexto.Set<RegistoTeste>().IgnoreQueryFilters(),
            1 => contexto.Set<RegistoTeste>().IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa]),
            2 => contexto.Set<RegistoTeste>().IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa])
                .AsNoTracking().AsTracking(),
            3 => contexto.Set<RegistoTeste>().IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa])
                .AsTracking(QueryTrackingBehavior.TrackAll),
            _ => contexto.Set<RegistoTeste>().IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa]),
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => consulta.ToListAsync(Ct));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Consultar_AsNoTrackingSoNaSubquery_Lanca(string sgbd)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var consulta = contexto.Set<RegistoTeste>().IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa])
            .Where(r => contexto.Set<Empresa>().AsNoTracking().Any(e => e.Id == r.EmpresaId));

        await Assert.ThrowsAsync<InvalidOperationException>(() => consulta.ToListAsync(Ct));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Consultar_AsTrackingNaSubquery_Lanca(string sgbd)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var consulta = contexto.Set<RegistoTeste>().IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa]).AsNoTracking()
            .Where(r => contexto.Set<Empresa>().AsTracking().Any(e => e.Id == r.EmpresaId));

        await Assert.ThrowsAsync<InvalidOperationException>(() => consulta.ToListAsync(Ct));
    }

    /// <summary>false: sem AsNoTracking (recusa); true: com AsNoTracking (3 registos).</summary>
    public static IEnumerable<TheoryDataRow<string, bool>> VariantesContar => Sgbds.Com(false, true);

    [Theory]
    [MemberData(nameof(VariantesContar))]
    public async Task Contar_IgnorandoFiltro(string sgbd, bool semTracking)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var consulta = contexto.Set<RegistoTeste>().IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa]);

        if (semTracking)
        {
            Assert.Equal(3, await consulta.AsNoTracking().CountAsync(Ct));
        }
        else
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => consulta.CountAsync(Ct));
        }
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

    /// <summary>false: subquery escrita no lambda; true: IQueryable guardado numa variável local.</summary>
    public static IEnumerable<TheoryDataRow<string, bool>> VariantesSubquery => Sgbds.Com(false, true);

    [Theory]
    [MemberData(nameof(VariantesSubquery))]
    public async Task Consultar_IgnorandoFiltroSoNaSubquery_Lanca(string sgbd, bool emVariavel)
    {
        var bd = await PrepararAsync(sgbd);
        await using var contexto = bd.Abrir(bd.A);
        var subquery = contexto.Set<RegistoTeste>().IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa]);
        var consulta = emVariavel
            ? contexto.Set<Empresa>().Where(e => subquery.Any(r => r.EmpresaId == e.Id))
            : contexto.Set<Empresa>().Where(e => contexto.Set<RegistoTeste>()
                .IgnoreQueryFilters(new[] { ModeloExtensions.FiltroEmpresa }).Any(r => r.EmpresaId == e.Id));

        await Assert.ThrowsAsync<InvalidOperationException>(() => consulta.ToListAsync(Ct));
    }
}
