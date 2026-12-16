using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.SampleData.Tests;

public class GeradorDadosFicticiosTests
{
    private static List<Empresa> Gerar(int semente, int quantidade)
    {
        var gerador = new GeradorDadosFicticios(semente);
        return [.. Enumerable.Range(0, quantidade).Select(_ => gerador.GerarEmpresa())];
    }

    [Fact]
    public void GerarEmpresa_VinteEmpresas_FusoMaputo()
    {
        Assert.All(Gerar(42, 20), e => Assert.Equal("Africa/Maputo", e.Fuso));
    }

    [Fact]
    public void GerarEmpresa_Semente42_PrimeiroNuitFixo()
    {
        // Valor de new Random(42).Next(100_000_000, 1_000_000_000) no .NET 11.
        var empresa = new GeradorDadosFicticios(42).GerarEmpresa();

        Assert.Equal("701295819", empresa.NumeroFiscal);
    }

    [Fact]
    public void GerarEmpresa_MesmaSemente_MesmasEmpresas()
    {
        var a = Gerar(7, 20);
        var b = Gerar(7, 20);

        Assert.Equal(a.Select(e => e.Nome), b.Select(e => e.Nome));
        Assert.Equal(a.Select(e => e.NumeroFiscal), b.Select(e => e.NumeroFiscal));
    }

    [Fact]
    public void GerarEmpresa_SementesDiferentes_NuitDiferentes()
    {
        var a = Gerar(1, 20).Select(e => e.NumeroFiscal);
        var b = Gerar(2, 20).Select(e => e.NumeroFiscal);

        Assert.NotEqual(a, b);
    }

    [Fact]
    public void GerarEmpresa_MilEmpresas_NuitValidosEUnicos()
    {
        var empresas = Gerar(42, 1000);

        Assert.All(empresas, e => Assert.True(NumeroFiscal.EValido("MZ", e.NumeroFiscal)));
        Assert.Equal(1000, empresas.Select(e => e.NumeroFiscal).Distinct().Count());
    }

    [Fact]
    public void GerarEmpresa_VinteEmpresas_PaisMzEFormaJuridica()
    {
        var empresas = Gerar(42, 20);

        Assert.All(empresas, e =>
        {
            Assert.Equal("MZ", e.Pais);
            Assert.True(
                e.Nome.EndsWith("Lda", StringComparison.Ordinal)
                || e.Nome.EndsWith("SA", StringComparison.Ordinal)
                || e.Nome.EndsWith("& Filhos", StringComparison.Ordinal),
                e.Nome);
        });
    }

    [Fact]
    public void GerarNomePessoa_MesmaSemente_MesmosNomes()
    {
        var a = new GeradorDadosFicticios(7);
        var b = new GeradorDadosFicticios(7);

        Assert.Equal(
            Enumerable.Range(0, 20).Select(_ => a.GerarNomePessoa()),
            Enumerable.Range(0, 20).Select(_ => b.GerarNomePessoa()));
    }

    [Fact]
    public void GerarNomePessoa_Sempre_NomeProprioEApelido()
    {
        var gerador = new GeradorDadosFicticios(7);

        var nomes = Enumerable.Range(0, 20).Select(_ => gerador.GerarNomePessoa()).ToList();

        Assert.All(nomes, n =>
        {
            Assert.Equal(2, n.Split(' ').Length);
            Assert.True(n.Length <= 200, n);
        });
    }
}
