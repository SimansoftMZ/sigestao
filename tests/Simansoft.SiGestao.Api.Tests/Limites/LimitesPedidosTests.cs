using Microsoft.Extensions.Logging.Abstractions;

using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Api.Seguranca;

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

    [Theory]
    [InlineData(Contador.Publico)]
    [InlineData(Contador.Autenticado)]
    public void TentarEnvio_JanelaDeslizante_LibertaUmaHoraDepoisDoPrimeiro(Contador contador)
    {
        var relogio = new RelogioAjustavel();
        var primeiro = relogio.Agora;
        using var limites = new LimitesPedidos(relogio, NullLogger<LimitesPedidos>.Instance);
        var tentar = De(limites, contador);
        Assert.True(tentar("ana@exemplo.test", out _));
        relogio.Agora = primeiro.AddMinutes(10);
        Assert.True(tentar("ana@exemplo.test", out _));
        relogio.Agora = primeiro.AddMinutes(20);
        Assert.True(tentar("ana@exemplo.test", out _));

        relogio.Agora = primeiro.AddMinutes(30);
        var recusado = tentar("ana@exemplo.test", out var esperar);

        Assert.False(recusado);
        Assert.Equal(TimeSpan.FromMinutes(30), esperar);

        relogio.Agora = primeiro.AddHours(1).AddSeconds(1);
        Assert.True(tentar("ana@exemplo.test", out _));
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

    [Fact]
    public void TentarRegistoChaveAcesso_31NaMesmaHora_RecusaELibertaUmaHoraDepois()
    {
        var relogio = new RelogioAjustavel();
        using var limites = new LimitesPedidos(relogio, NullLogger<LimitesPedidos>.Instance);
        for (var i = 0; i < 30; i++)
        {
            Assert.True(limites.TentarRegistoChaveAcesso("utilizador:a", out _));
        }

        var recusado = limites.TentarRegistoChaveAcesso("utilizador:a", out var esperar);

        Assert.False(recusado);
        Assert.True(esperar > TimeSpan.Zero);
        Assert.True(limites.TentarRegistoChaveAcesso("utilizador:b", out _));
        relogio.Agora = relogio.Agora.AddHours(1).AddSeconds(1);
        Assert.True(limites.TentarRegistoChaveAcesso("utilizador:a", out _));
    }

    [Fact]
    public void RegistosConcluidos_LimiteDasOpcoes_RecusaEDepoisDe24HorasLiberta()
    {
        var relogio = new RelogioAjustavel();
        using var limites = new LimitesPedidos(relogio, NullLogger<LimitesPedidos>.Instance, new OpcoesIdentidade(RegistosPorIpPorDia: 2));
        limites.RegistosConcluidos.Reservar("203.0.113.1", out _)!.Contar();
        limites.RegistosConcluidos.Reservar("203.0.113.1", out _)!.Contar();

        var terceira = limites.RegistosConcluidos.Reservar("203.0.113.1", out var esperar);

        Assert.Null(terceira);
        Assert.True(esperar > TimeSpan.Zero);
        relogio.Agora = relogio.Agora.AddHours(24).AddSeconds(1);
        Assert.NotNull(limites.RegistosConcluidos.Reservar("203.0.113.1", out _));
    }
}
