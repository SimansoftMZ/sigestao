using Microsoft.Extensions.Logging.Abstractions;

using Simansoft.SiGestao.Api.Limites;

namespace Simansoft.SiGestao.Api.Tests.Limites;

public class LimitesPedidosTests
{
    public enum Contador
    {
        Publico,
        Autenticado,
    }

    private delegate bool Tentar(string chave, out TimeSpan esperar);

    private static Tentar De(LimitesPedidos limites, Contador contador) =>
        contador == Contador.Publico ? limites.TentarEnvioPublico : limites.TentarEnvioAutenticado;

    [Theory]
    [InlineData(Contador.Publico)]
    [InlineData(Contador.Autenticado)]
    public void TentarEnvio_QuartoNaMesmaHora_Recusa(Contador contador)
    {
        using var limites = new LimitesPedidos(new RelogioAjustavel(), NullLogger<LimitesPedidos>.Instance);
        var tentar = De(limites, contador);
        for (var i = 0; i < 3; i++)
        {
            Assert.True(tentar("ana@exemplo.test", out _));
        }

        var quarto = tentar("ana@exemplo.test", out var esperar);

        Assert.False(quarto);
        Assert.True(esperar > TimeSpan.Zero);
        Assert.True(tentar("rui@exemplo.test", out _));
    }

    [Fact]
    public void TentarEnvio_ContadoresSeparados_NaoSePartilham()
    {
        using var limites = new LimitesPedidos(new RelogioAjustavel(), NullLogger<LimitesPedidos>.Instance);
        for (var i = 0; i < 3; i++)
        {
            Assert.True(limites.TentarEnvioPublico("X", out _));
        }

        Assert.True(limites.TentarEnvioAutenticado("X", out _));
    }
}
