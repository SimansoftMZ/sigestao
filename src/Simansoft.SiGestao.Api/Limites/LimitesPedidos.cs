using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Simansoft.SiGestao.Api.Seguranca;

namespace Simansoft.SiGestao.Api.Limites;

/// <summary>Limites dos pedidos anónimos: o contador de falhas de entrada e os limitadores por email que os endpoints das fases seguintes chamam. Em memória, por instância.</summary>
internal sealed class LimitesPedidos : IDisposable
{
    /// <summary>Nome da política por IP dos endpoints públicos.</summary>
    public const string Publico = "publico";

    /// <summary>Nome da política por IP dos endpoints de autenticação.</summary>
    public const string Autenticacao = "autenticacao";

    private readonly ContadorReservas _publico;
    private readonly ContadorReservas _autenticado;

    public LimitesPedidos(TimeProvider relogio, ILogger<LimitesPedidos> logger, OpcoesIdentidade? identidade = null)
    {
        FalhasEntrada = new ContadorReservas("falhas-entrada", 20, TimeSpan.FromHours(1), relogio, logger);
        RegistosConcluidos = new ContadorReservas("registos-concluidos", identidade?.RegistosPorIpPorDia ?? 5, TimeSpan.FromDays(1), relogio, logger);
        // Sem log: a chave destes contadores é um email, que nunca vai para os logs.
        _publico = new ContadorReservas("envio-publico", 3, TimeSpan.FromHours(1), relogio, NullLogger.Instance);
        _autenticado = new ContadorReservas("envio-autenticado", 3, TimeSpan.FromHours(1), relogio, NullLogger.Instance);
    }

    /// <summary>Falhas de entrada por IP: 20 por hora.</summary>
    public ContadorReservas FalhasEntrada { get; }

    /// <summary>Registos concluídos por IP: 5 por dia, ou o das opções.</summary>
    public ContadorReservas RegistosConcluidos { get; }

    /// <summary>Tenta um envio público (3 por hora por chave).</summary>
    public bool TentarEnvioPublico(string chave, out TimeSpan esperar) => Tentar(_publico, chave, out esperar);

    /// <summary>Tenta um envio de um utilizador autenticado (3 por hora por chave).</summary>
    public bool TentarEnvioAutenticado(string chave, out TimeSpan esperar) => Tentar(_autenticado, chave, out esperar);

    /// <summary>Responde 429 com <c>Retry-After</c> em segundos inteiros, arredondado para cima.</summary>
    public static IResult Recusar(HttpContext contexto, TimeSpan esperar)
    {
        contexto.Response.Headers.RetryAfter = ((int)Math.Ceiling(esperar.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return TypedResults.Problem("Demasiados pedidos. Tente de novo mais tarde.", statusCode: StatusCodes.Status429TooManyRequests);
    }

    // Os contadores não guardam recursos; mantém-se IDisposable pelo contrato com os testes e o contentor.
    public void Dispose()
    {
    }

    private static bool Tentar(ContadorReservas contador, string chave, out TimeSpan esperar)
    {
        using var reserva = contador.Reservar(chave, out esperar);
        reserva?.Contar();
        return reserva is not null;
    }
}
