using System.Threading.RateLimiting;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Simansoft.SiGestao.Api.Limites;

/// <summary>Limites dos pedidos anónimos: o contador de falhas de entrada e os limitadores por email que os endpoints das fases seguintes chamam. Em memória, por instância.</summary>
internal sealed class LimitesPedidos : IDisposable
{
    /// <summary>Nome da política por IP dos endpoints públicos.</summary>
    public const string Publico = "publico";

    /// <summary>Nome da política por IP dos endpoints de autenticação.</summary>
    public const string Autenticacao = "autenticacao";

    private static readonly FixedWindowRateLimiterOptions TresPorHora = new() { PermitLimit = 3, Window = TimeSpan.FromHours(1), QueueLimit = 0 };

    private readonly PartitionedRateLimiter<string> _publico = PartitionedRateLimiter.Create<string, string>(c => RateLimitPartition.GetFixedWindowLimiter(c, _ => TresPorHora));
    private readonly PartitionedRateLimiter<string> _autenticado = PartitionedRateLimiter.Create<string, string>(c => RateLimitPartition.GetFixedWindowLimiter(c, _ => TresPorHora));

    public LimitesPedidos(TimeProvider relogio, ILogger<LimitesPedidos> logger) =>
        FalhasEntrada = new ContadorReservas("falhas-entrada", 20, TimeSpan.FromHours(1), relogio, logger);

    /// <summary>Falhas de entrada por IP: 20 por hora.</summary>
    public ContadorReservas FalhasEntrada { get; }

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

    public void Dispose()
    {
        _publico.Dispose();
        _autenticado.Dispose();
    }

    private static bool Tentar(PartitionedRateLimiter<string> limitador, string chave, out TimeSpan esperar)
    {
        using var licenca = limitador.AttemptAcquire(chave);
        esperar = licenca.IsAcquired ? TimeSpan.Zero
            : licenca.TryGetMetadata(MetadataName.RetryAfter, out var tempo) ? tempo : TresPorHora.Window;
        return licenca.IsAcquired;
    }
}
