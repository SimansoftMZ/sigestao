using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.SampleData.Cenarios;

namespace Simansoft.SiGestao.SampleData.Tests.Cenarios;

public class DemonstracaoTests
{
    [Fact]
    public void CriarEmpresas_Sempre_TresFixasEVinteGeradas()
    {
        var empresas = new Demonstracao().CriarEmpresas();

        Assert.Equal(23, empresas.Count);
        Assert.Equal(
            [
                ("Ferragens da Matola, Lda", "MZ", "400000001"),
                ("Transportes da Beira, SA", "MZ", "400000002"),
                ("Machava & Filhos", "MZ", "400000003"),
            ],
            empresas.Take(3).Select(e => (e.Nome, e.Pais, e.NumeroFiscal)));
        var gerador = new GeradorDadosFicticios(42);
        var geradas = Enumerable.Range(0, 20).Select(_ => gerador.GerarEmpresa());
        Assert.Equal(
            geradas.Select(e => (e.Nome, e.Pais, e.NumeroFiscal)),
            empresas.Skip(3).Select(e => (e.Nome, e.Pais, e.NumeroFiscal)));
    }

    [Fact]
    public void CriarEmpresas_Sempre_TodasComFusoMaputo()
    {
        var empresas = new Demonstracao().CriarEmpresas();

        Assert.Equal(23, empresas.Count);
        Assert.All(empresas, e => Assert.Equal("Africa/Maputo", e.Fuso));
    }

    [Fact]
    public void CriarEmpresas_DuasVezes_MesmosNomesENuit()
    {
        var cenario = new Demonstracao();

        var a = cenario.CriarEmpresas();
        var b = cenario.CriarEmpresas();

        Assert.Equal(a.Select(e => (e.Nome, e.NumeroFiscal)), b.Select(e => (e.Nome, e.NumeroFiscal)));
    }

    [Fact]
    public void CriarSeries_EmpresasFixas_FtAENcA()
    {
        var cenario = new Demonstracao();

        var fixas = cenario.CriarEmpresas().Take(3).ToList();

        Assert.Equal(3, fixas.Count);
        Assert.All(fixas, e => Assert.Equal(
            new[] { ("FT", "A"), ("NC", "A") },
            cenario.CriarSeries(e).Select(s => (s.TipoDocumento, s.Codigo))));
    }

    [Fact]
    public void CriarSeries_EmpresasGeradas_SoFtASemContinuacao()
    {
        var cenario = new Demonstracao();

        var geradas = cenario.CriarEmpresas().Skip(3).ToList();

        Assert.Equal(20, geradas.Count);
        Assert.All(geradas, e => Assert.Equal(new[] { new SerieFicticia("FT", "A") }, cenario.CriarSeries(e)));
    }

    [Fact]
    public void CriarSeries_EmpresaDeOutroCenario_NenhumaSerie()
    {
        var gerador = new GeradorDadosFicticios(7);
        var outras = new[]
        {
            new Empresa("Loja de Chimoio, Lda", "MZ", "400000010", "Africa/Maputo"),
            gerador.GerarEmpresa(),
            new Empresa("Empresa PT, Lda", "PT", "400000001", "Europe/Lisbon"),
        };
        var cenario = new Demonstracao();

        Assert.All(outras, e => Assert.Empty(cenario.CriarSeries(e)));
    }

    [Fact]
    public void CriarSeries_PrimeiraFixa_FtAContinuaDo1234()
    {
        var cenario = new Demonstracao();
        var empresas = cenario.CriarEmpresas();

        var series = empresas.Select(e => (Empresa: e, Series: cenario.CriarSeries(e))).ToList();

        Assert.Equal(26, series.Sum(x => x.Series.Count));
        var comContinuacao = series.SelectMany(x => x.Series.Select(s => (x.Empresa, Serie: s))).Where(x => x.Serie.UltimoNumero is not null).ToList();
        var unica = Assert.Single(comContinuacao);
        Assert.Equal("400000001", unica.Empresa.NumeroFiscal);
        Assert.Equal(new SerieFicticia("FT", "A", 1234, new DateOnly(2026, 6, 30)), unica.Serie);
    }

    [Fact]
    public void CriarSeries_DuasExecucoes_Iguais()
    {
        static List<(string, SerieFicticia)> Sequencia(Demonstracao cenario) =>
            [.. cenario.CriarEmpresas().SelectMany(e => cenario.CriarSeries(e).Select(s => (e.NumeroFiscal, s)))];

        var a = Sequencia(new Demonstracao());
        var b = Sequencia(new Demonstracao());

        Assert.Equal(26, a.Count);
        Assert.Equal(a, b);
    }

    [Fact]
    public void CriarEmpresas_Sempre_NuitUnicos()
    {
        var empresas = new Demonstracao().CriarEmpresas();

        Assert.Equal(23, empresas.Select(e => e.NumeroFiscal).Distinct().Count());
    }

    [Fact]
    public void CriarUtilizadores_Sempre_VinteOitoComEmailsUnicosEmExemploTest()
    {
        var utilizadores = new Demonstracao().CriarUtilizadores();

        Assert.Equal(28, utilizadores.Count);
        Assert.Equal(28, utilizadores.Select(u => u.Email.ToUpperInvariant()).Distinct().Count());
        Assert.All(utilizadores, u => Assert.EndsWith("@exemplo.test", u.Email, StringComparison.OrdinalIgnoreCase));
        var administrador = Assert.Single(utilizadores, u => u.AdministradorInstalacao);
        Assert.Equal("admin@exemplo.test", administrador.Email);
    }

    [Fact]
    public void CriarUtilizadores_DuasExecucoes_Iguais()
    {
        var a = new Demonstracao().CriarUtilizadores();
        var b = new Demonstracao().CriarUtilizadores();

        Assert.Equal(28, a.Count);
        Assert.Equal(a.Select(u => (u.Nome, u.Email)), b.Select(u => (u.Nome, u.Email)));
    }

    [Fact]
    public void CriarPerfis_EmpresasFixas_ITEConsulta()
    {
        var cenario = new Demonstracao();

        var fixas = cenario.CriarEmpresas().Take(3).ToList();

        Assert.Equal(3, fixas.Count);
        Assert.All(fixas, e =>
        {
            var perfis = cenario.CriarPerfis(e);
            Assert.Equal(["IT", "Consulta"], perfis.Select(p => p.Nome));
            Assert.Equal(["Acessos.Gerir", "Utilizadores.RedefinirPalavraPasse"], perfis[0].Permissoes.Order(StringComparer.Ordinal));
            Assert.Empty(perfis[1].Permissoes);
        });
    }

    [Fact]
    public void CriarPerfis_EmpresasGeradasOuOutra_Nenhum()
    {
        var cenario = new Demonstracao();
        var geradas = cenario.CriarEmpresas().Skip(3).ToList();
        var outra = new Empresa("Empresa PT, Lda", "PT", "400000001", "Europe/Lisbon");

        Assert.Equal(20, geradas.Count);
        Assert.All(geradas, e => Assert.Empty(cenario.CriarPerfis(e)));
        Assert.Empty(cenario.CriarPerfis(outra));
    }

    [Fact]
    public void CriarAcessos_Cenario_VinteNoveCoerentes()
    {
        var cenario = new Demonstracao();
        var empresas = cenario.CriarEmpresas();
        var emails = cenario.CriarUtilizadores().Select(u => u.Email).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var porEmpresa = empresas.Select(e => (Empresa: e, Acessos: cenario.CriarAcessos(e), Perfis: cenario.CriarPerfis(e))).ToList();

        Assert.Equal(29, porEmpresa.Sum(x => x.Acessos.Count));
        foreach (var (_, acessos, perfis) in porEmpresa)
        {
            Assert.All(acessos, a =>
            {
                Assert.Contains(a.Email, emails);
                Assert.True(a.Perfil == "Administrador" || perfis.Any(p => p.Nome == a.Perfil), a.Perfil);
            });
            if (acessos.Count > 0)
            {
                Assert.Contains(acessos, a => a.Perfil == "Administrador");
            }
        }

        Assert.All(porEmpresa.Take(3), x => Assert.Contains(
            x.Acessos, a => a.Email.StartsWith("contabilista@", StringComparison.OrdinalIgnoreCase) && a.Perfil == "Consulta"));
    }

    [Fact]
    public void CriarConvites_PrimeiraFixa_ConvidadoComConsulta()
    {
        var cenario = new Demonstracao();
        var primeira = cenario.CriarEmpresas()[0];

        var convites = cenario.CriarConvites(primeira);

        Assert.Equal("400000001", primeira.NumeroFiscal);
        Assert.Equal([new ConviteFicticio("convidado@exemplo.test", "Consulta")], convites);
        Assert.Contains(cenario.CriarPerfis(primeira), p => p.Nome == "Consulta");
        Assert.DoesNotContain(cenario.CriarUtilizadores(), u => string.Equals(u.Email, "convidado@exemplo.test", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CriarConvites_OutrasEmpresas_Nenhum()
    {
        var cenario = new Demonstracao();
        var outras = cenario.CriarEmpresas().Skip(1).Append(new Empresa("Empresa PT, Lda", "PT", "400000001", "Europe/Lisbon")).ToList();

        Assert.Equal(23, outras.Count);
        Assert.All(outras, e => Assert.Empty(cenario.CriarConvites(e)));
    }

    [Fact]
    public void CriarConvites_DuasExecucoes_Iguais()
    {
        static List<(string, ConviteFicticio)> Sequencia(Demonstracao cenario) =>
            [.. cenario.CriarEmpresas().SelectMany(e => cenario.CriarConvites(e).Select(c => (e.NumeroFiscal, c)))];

        var a = Sequencia(new Demonstracao());
        var b = Sequencia(new Demonstracao());

        Assert.Single(a);
        Assert.Equal(a, b);
    }
}
