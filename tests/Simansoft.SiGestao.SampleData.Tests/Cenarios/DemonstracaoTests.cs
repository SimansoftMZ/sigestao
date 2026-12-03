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
    public void CriarEmpresas_Sempre_NuitUnicos()
    {
        var empresas = new Demonstracao().CriarEmpresas();

        Assert.Equal(23, empresas.Select(e => e.NumeroFiscal).Distinct().Count());
    }
}
