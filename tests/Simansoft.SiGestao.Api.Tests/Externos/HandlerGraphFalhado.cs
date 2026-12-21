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
    CharsetInvalidoDebugToken,
    CharsetInvalidoMe,
    MetadadosLimitado500,
    MetadadosLimitadoRede,
    JwksLimitado500,
    JwksLimitadoRede,
}

/// <summary>
/// Falha os pedidos a <c>graph.facebook.com</c> pelo <see cref="Modo"/> (nulo: segue para o handler interno);
/// tudo o resto vai para o handler interno, ou responde 404 se não houver.
/// </summary>
public sealed class HandlerGraphFalhado(HttpMessageHandler? interno = null) : DelegatingHandler(interno ?? new Nada())
{
    /// <summary>Falha a aplicar; nulo deixa passar.</summary>
    public ModoGraph? Modo { get; set; }

    /// <summary>URIs pedidos ao Graph, por ordem.</summary>
    public List<Uri> Pedidos { get; } = [];

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri?.Host == "graph.facebook.com")
        {
            Pedidos.Add(request.RequestUri);
        }

        if (Modo is { } charset && charset is ModoGraph.CharsetInvalidoDebugToken or ModoGraph.CharsetInvalidoMe)
        {
            // Responde como o handler interno, mas com um charset que não existe, no pedido visado.
            var resposta = await base.SendAsync(request, cancellationToken);
            var visado = charset == ModoGraph.CharsetInvalidoMe ? "/me" : "/debug_token";
            if (request.RequestUri?.AbsolutePath.EndsWith(visado, StringComparison.Ordinal) == true)
            {
                var corpo = await resposta.Content.ReadAsStringAsync(cancellationToken);
                resposta.Content.Dispose();
                resposta.Content = new StringContent(corpo, Encoding.UTF8, "application/json");
                resposta.Content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse("application/json; charset=nao-existe");
            }

            return resposta;
        }

        return await Enviar(request, cancellationToken);
    }

    private Task<HttpResponseMessage> Enviar(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (Modo is not { } modo || request.RequestUri?.Host != HostVisado(modo))
        {
            return base.SendAsync(request, cancellationToken);
        }

        return modo switch
        {
            ModoGraph.Erro500 or ModoGraph.MetadadosLimitado500 or ModoGraph.JwksLimitado500 => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)),
            ModoGraph.Rede or ModoGraph.MetadadosLimitadoRede or ModoGraph.JwksLimitadoRede => Task.FromException<HttpResponseMessage>(new HttpRequestException("Sem rede.")),
            ModoGraph.Timeout => Task.FromException<HttpResponseMessage>(new TaskCanceledException("Tempo esgotado.", new TimeoutException())),
            ModoGraph.CorpoGrande => Task.FromResult(Resposta(new string('x', 300 * 1024), "application/json")),
            _ => Task.FromResult(Resposta("isto não é JSON", "text/plain")),
        };
    }

    // Os modos do Limited Login falham os metadados (limited.facebook.com) ou o JWKS do emissor falso; os outros, o Graph.
    private static string HostVisado(ModoGraph modo) => modo switch
    {
        ModoGraph.MetadadosLimitado500 or ModoGraph.MetadadosLimitadoRede => "limited.facebook.com",
        ModoGraph.JwksLimitado500 or ModoGraph.JwksLimitadoRede => "jwks.exemplo.test",
        _ => "graph.facebook.com",
    };

    private static HttpResponseMessage Resposta(string corpo, string tipo) =>
        new(HttpStatusCode.OK) { Content = new StringContent(corpo, Encoding.UTF8, tipo) };

    private sealed class Nada : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
