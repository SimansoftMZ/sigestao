using Microsoft.Extensions.Configuration;

using Simansoft.SiGestao.Api.Seguranca;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class OpcoesIdentidadeTests
{
    [Fact]
    public void Ler_SemChaves_DesligadoE5()
    {
        var opcoes = OpcoesIdentidade.Ler(new ConfigurationBuilder().Build());

        Assert.False(opcoes.AutoRegisto);
        Assert.Equal(5, opcoes.RegistosPorIpPorDia);
        Assert.Equal(opcoes, OpcoesIdentidade.Ler(null));
    }

    [Theory]
    [InlineData("Identidade:AutoRegisto", "talvez")]
    [InlineData("Identidade:RegistosPorIpPorDia", "0")]
    [InlineData("Identidade:RegistosPorIpPorDia", "x")]
    public void Ler_ValorInvalido_LancaInvalidOperationException(string chave, string valor)
    {
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [chave] = valor }).Build();

        var excepcao = Assert.Throws<InvalidOperationException>(() => OpcoesIdentidade.Ler(configuracao));

        Assert.Contains(chave, excepcao.Message, StringComparison.Ordinal);
    }
}
