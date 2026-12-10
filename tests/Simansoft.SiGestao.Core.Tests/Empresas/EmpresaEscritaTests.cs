using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Tests.Dados;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Empresas;

public class EmpresaEscritaTests(ContentoresSgbd contentores)
{
    public enum Activa
    {
        Outra,
        Nenhuma,
    }

    public enum Fixa
    {
        Pais,
        NumeroFiscal,
        UpdateDesligada,
    }

    private const string EmpresaNovaComActiva = "Uma empresa nova grava-se sem empresa activa.";
    private const string AlteradaSemSerActiva = "Uma empresa só se altera com ela própria activa.";
    private const string PropriedadeFixa = "De uma empresa só se alteram o nome e o fuso.";
    private const string EmpresaEliminada = "Uma empresa não se apaga.";

    public static IEnumerable<TheoryDataRow<string, Activa>> TodasAsActivas =>
        Sgbds.Com(Activa.Outra, Activa.Nenhuma);

    public static IEnumerable<TheoryDataRow<string, Fixa>> TodasAsFixas =>
        Sgbds.Com(Fixa.Pais, Fixa.NumeroFiscal, Fixa.UpdateDesligada);

    private static async Task<Empresa> LerSemTrackingAsync(BaseTeste bd, Guid id)
    {
        await using var contexto = bd.Abrir(null);
        return await contexto.Set<Empresa>().AsNoTracking()
            .SingleAsync(e => e.Id == id, TestContext.Current.CancellationToken);
    }

    private static async Task<int> ContarAsync(BaseTeste bd)
    {
        await using var contexto = bd.Abrir(null);
        return await contexto.Set<Empresa>().AsNoTracking().CountAsync(TestContext.Current.CancellationToken);
    }

    private static async Task AssertLinhaIntactaAsync(BaseTeste bd)
    {
        var a = await LerSemTrackingAsync(bd, bd.A);

        Assert.Equal("Empresa A", a.Nome);
        Assert.Equal("MZ", a.Pais);
        Assert.Equal("400000001", a.NumeroFiscal);
        Assert.Equal("Africa/Maputo", a.Fuso);
        Assert.Equal(1, a.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_EmpresaNovaComEmpresaActiva_LancaInvalidOperationExceptionENaoGrava(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        await using var contexto = bd.Abrir(bd.A);
        contexto.Add(new Empresa("Empresa C", "MZ", "400000017", "Africa/Maputo"));

        var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(
            () => contexto.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(EmpresaNovaComActiva, excepcao.Message);
        Assert.Equal(2, await ContarAsync(bd));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_EmpresaNovaSemEmpresaActiva_GravaComVersao1(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var c = new Empresa("Empresa C", "MZ", "400000017", "Africa/Maputo");
        await using (var contexto = bd.Abrir(null))
        {
            contexto.Add(c);
            await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(3, await ContarAsync(bd));
        Assert.Equal(1, (await LerSemTrackingAsync(bd, c.Id)).Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_NomeEFusoComAPropriaEmpresaActiva_GravaComVersaoSeguinte(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        await using (var contexto = bd.Abrir(bd.A))
        {
            var a = await contexto.Set<Empresa>().SingleAsync(e => e.Id == bd.A, ct);
            a.Nome = "Empresa A2";
            a.Fuso = "Europe/Lisbon";
            await contexto.SaveChangesAsync(ct);
        }

        var lida = await LerSemTrackingAsync(bd, bd.A);

        Assert.Equal("Empresa A2", lida.Nome);
        Assert.Equal("Europe/Lisbon", lida.Fuso);
        Assert.Equal("MZ", lida.Pais);
        Assert.Equal("400000001", lida.NumeroFiscal);
        Assert.Equal(2, lida.Versao);
    }

    [Theory]
    [MemberData(nameof(TodasAsActivas))]
    public async Task SaveChanges_EmpresaAlteradaSemSerAActiva_LancaInvalidOperationExceptionEMantemLinha(string sgbd, Activa activa)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        await using (var contexto = bd.Abrir(activa == Activa.Outra ? bd.B : null))
        {
            var a = await contexto.Set<Empresa>().SingleAsync(e => e.Id == bd.A, ct);
            a.Nome = "Outro nome";

            var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.SaveChangesAsync(ct));

            Assert.Equal(AlteradaSemSerActiva, excepcao.Message);
        }

        await AssertLinhaIntactaAsync(bd);
    }

    [Theory]
    [MemberData(nameof(TodasAsFixas))]
    public async Task SaveChanges_PropriedadeFixaAlterada_LancaInvalidOperationExceptionEMantemLinha(string sgbd, Fixa fixa)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        await using (var contexto = bd.Abrir(bd.A))
        {
            Empresa a;
            if (fixa == Fixa.UpdateDesligada)
            {
                a = await LerSemTrackingAsync(bd, bd.A);
                contexto.Update(a);
            }
            else
            {
                a = await contexto.Set<Empresa>().SingleAsync(e => e.Id == bd.A, ct);
                a.Nome = "Outro nome";
                if (fixa == Fixa.Pais)
                {
                    contexto.Entry(a).Property(e => e.Pais).CurrentValue = "PT";
                }
                else
                {
                    contexto.Entry(a).Property(e => e.NumeroFiscal).CurrentValue = "400000017";
                }
            }

            var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.SaveChangesAsync(ct));

            Assert.Equal(PropriedadeFixa, excepcao.Message);
        }

        await AssertLinhaIntactaAsync(bd);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SaveChanges_EmpresaEliminada_LancaInvalidOperationExceptionEMantemLinha(string sgbd)
    {
        var bd = await BaseTeste.CriarAsync(contentores, sgbd);
        var ct = TestContext.Current.CancellationToken;
        await using (var contexto = bd.Abrir(bd.A))
        {
            var a = await contexto.Set<Empresa>().SingleAsync(e => e.Id == bd.A, ct);
            contexto.Remove(a);

            var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.SaveChangesAsync(ct));

            Assert.Equal(EmpresaEliminada, excepcao.Message);
        }

        await AssertLinhaIntactaAsync(bd);
    }
}
