using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Dados;

public class LeituraTests(ContentoresSgbd contentores)
{
    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Consultar_SemEmpresaActiva_NaoDevolveNada(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await bd.GravarAsync(bd.A, 1);
        await bd.GravarAsync(bd.B, 2);
        await using var contexto = bd.Abrir(null);

        var registos = await contexto.Set<RegistoTeste>().ToListAsync(TestContext.Current.CancellationToken);

        Assert.Empty(registos);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Consultar_ComEmpresaActiva_SoDevolveDessaEmpresa(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await bd.GravarAsync(bd.A, 1);
        await bd.GravarAsync(bd.B, 2);
        await using var contextoA = bd.Abrir(bd.A);
        await using var contextoB = bd.Abrir(bd.B);

        var deA = await contextoA.Set<RegistoTeste>().ToListAsync(TestContext.Current.CancellationToken);
        var deB = await contextoB.Set<RegistoTeste>().ToListAsync(TestContext.Current.CancellationToken);

        Assert.Single(deA);
        Assert.Equal(2, deB.Count);
    }
}
