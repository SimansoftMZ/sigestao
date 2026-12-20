using Microsoft.Extensions.Logging;

using Simansoft.SiGestao.Api.Seguranca;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public sealed class RegistoUsoUnicoTests : IDisposable
{
    private const string Prefixo = RegistoUsoUnico.PrefixoRegistoChaveAcesso;

    private readonly RelogioAjustavel _relogio = new();
    private readonly LogsCapturados _logs = new();

    private RegistoUsoUnico Criar(int? tecto = null)
    {
        var logger = new LoggerFactory([_logs]).CreateLogger<RegistoUsoUnico>();
        return tecto is { } t ? new RegistoUsoUnico(_relogio, logger, t) : new RegistoUsoUnico(_relogio, logger);
    }

    public void Dispose() => _logs.Dispose();

    private DateTimeOffset Daqui(int minutos) => _relogio.Agora.AddMinutes(minutos);

    [Fact]
    public void TentarUsar_PrimeiraVez_Aceita()
    {
        var registo = Criar();

        Assert.True(registo.TentarUsar(Prefixo, "estado-1", Daqui(5)));
        Assert.Equal(1, registo.Entradas);
    }

    [Fact]
    public void TentarUsar_SegundaVez_Recusa()
    {
        var registo = Criar();
        Assert.True(registo.TentarUsar(Prefixo, "estado-1", Daqui(5)));

        Assert.False(registo.TentarUsar(Prefixo, "estado-1", Daqui(5)));
        Assert.Equal(1, registo.Entradas);
    }

    [Fact]
    public void TentarUsar_OutroPrefixo_Aceita()
    {
        var registo = Criar();
        Assert.True(registo.TentarUsar(Prefixo, "valor", Daqui(5)));

        Assert.True(registo.TentarUsar("outro-uso:", "valor", Daqui(5)));
        Assert.Equal(2, registo.Entradas);
    }

    [Fact]
    public void TentarUsar_TectoComExpiradas_DescartaEAceita()
    {
        var registo = Criar(tecto: 2);
        Assert.True(registo.TentarUsar(Prefixo, "a", Daqui(1)));
        Assert.True(registo.TentarUsar(Prefixo, "b", Daqui(1)));
        _relogio.Agora = Daqui(2);

        Assert.True(registo.TentarUsar(Prefixo, "c", Daqui(5)));
        Assert.Equal(1, registo.Entradas);
    }

    [Fact]
    public void TentarUsar_TectoSemExpiradas_RecusaEAvisaSemValor()
    {
        var registo = Criar(tecto: 2);
        Assert.True(registo.TentarUsar(Prefixo, "a", Daqui(10)));
        Assert.True(registo.TentarUsar(Prefixo, "b", Daqui(10)));

        Assert.False(registo.TentarUsar(Prefixo, "valor-secreto-c", Daqui(10)));

        Assert.Equal(2, registo.Entradas);
        var aviso = Assert.Single(_logs.Registos);
        Assert.DoesNotContain("valor-secreto-c", $"{aviso.Mensagem} {aviso.Excepcao}", StringComparison.Ordinal);
    }
}
