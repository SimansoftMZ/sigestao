using System.Net;
using System.Text;

namespace Simansoft.SiGestao.Api.Tests.Externos;

/// <summary>Como o Graph do Facebook falha, para os testes de indisponibilidade.</summary>
public enum ModoGraph
{
    Erro500,
    Rede,
    Timeout,
    CorpoGrande,
    TextoNaoJson,
}

/// <summary>
/// Falha os pedidos a <c>graph.facebook.com</c> pelo <see cref="Modo"/> (nulo: segue para o handler interno);
/// tudo o resto vai para o handler interno, ou responde 404 se não houver.
/// </summary>
public sealed class HandlerGraphFalhado(HttpMessageHandler? interno = null) : DelegatingHandler(interno ?? new Nada())
{
    /// <summary>Falha a aplicar; nulo deixa passar.</summary>
    public ModoGraph? Modo { get; set; }

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (Modo is not { } modo || request.RequestUri?.Host != "graph.facebook.com")
        {
            return base.SendAsync(request, cancellationToken);
        }

        return modo switch
        {
            ModoGraph.Erro500 => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)),
            ModoGraph.Rede => Task.FromException<HttpResponseMessage>(new HttpRequestException("Sem rede.")),
            ModoGraph.Timeout => Task.FromException<HttpResponseMessage>(new TaskCanceledException("Tempo esgotado.", new TimeoutException())),
            ModoGraph.CorpoGrande => Task.FromResult(Resposta(new string('x', 300 * 1024), "application/json")),
            _ => Task.FromResult(Resposta("isto não é JSON", "text/plain")),
        };
    }

    private static HttpResponseMessage Resposta(string corpo, string tipo) =>
        new(HttpStatusCode.OK) { Content = new StringContent(corpo, Encoding.UTF8, tipo) };

    private sealed class Nada : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
