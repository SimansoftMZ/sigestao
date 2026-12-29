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
    Metadados500,
    MetadadosRede,
    MetadadosTimeout,
    MetadadosPresos,
    Jwks500,
    JwksRede,
    ErroGraph4,
    ErroGraph190,
}

/// <summary>
/// Falha os pedidos a <c>graph.facebook.com</c> pelo <see cref="Modo"/> (nulo: segue para o handler interno);
/// tudo o resto vai para o handler interno, ou responde 404 se não houver.
/// </summary>
public sealed class HandlerGraphFalhado(HttpMessageHandler? interno = null) : DelegatingHandler(interno ?? new Nada())
{
    /// <summary>Texto da mensagem de erro do Graph em <see cref="ModoGraph.ErroGraph190"/>; nunca pode chegar ao log.</summary>
    public const string MensagemGraph = "mensagem-do-graph-nunca-no-log";

    private int _pedidosMetadados;

    /// <summary>Falha a aplicar; nulo deixa passar.</summary>
    public ModoGraph? Modo { get; set; }

    /// <summary>URIs pedidos ao Graph, por ordem.</summary>
    public List<Uri> Pedidos { get; } = [];

    /// <summary>Resposta a dar a qualquer pedido ao Graph, em vez da do handler interno; nulo não muda nada.</summary>
    public (int Estado, string Corpo, string Tipo)? RespostaGraph { get; set; }

    /// <summary>Descargas de metadados e de JWKS pedidas até agora.</summary>
    public int PedidosMetadados => Volatile.Read(ref _pedidosMetadados);

    /// <summary>Termina quando um pedido de metadados fica preso (<see cref="ModoGraph.MetadadosPresos"/>).</summary>
    public TaskCompletionSource Preso { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri?.Host == "graph.facebook.com")
        {
            Pedidos.Add(request.RequestUri);
            if (RespostaGraph is { } dada)
            {
                return Resposta(dada.Corpo, dada.Tipo, (HttpStatusCode)dada.Estado);
            }
        }

        if (EMetadados(request.RequestUri) || EJwks(request.RequestUri))
        {
            Interlocked.Increment(ref _pedidosMetadados);
        }

        if (Modo == ModoGraph.MetadadosPresos && EMetadados(request.RequestUri))
        {
            Preso.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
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
        if (Modo is not { } modo || !Visado(modo, request.RequestUri))
        {
            return base.SendAsync(request, cancellationToken);
        }

        return modo switch
        {
            ModoGraph.Erro500 or ModoGraph.Metadados500 or ModoGraph.Jwks500 => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)),
            ModoGraph.Rede or ModoGraph.MetadadosRede or ModoGraph.JwksRede => Task.FromException<HttpResponseMessage>(new HttpRequestException("Sem rede.")),
            ModoGraph.Timeout or ModoGraph.MetadadosTimeout => Task.FromException<HttpResponseMessage>(new TaskCanceledException("Tempo esgotado.", new TimeoutException())),
            ModoGraph.CorpoGrande => Task.FromResult(Resposta(new string('x', 300 * 1024), "application/json")),
            ModoGraph.ErroGraph4 => Task.FromResult(Resposta("""{"error":{"message":"limite","code":4}}""", "application/json", HttpStatusCode.BadRequest)),
            ModoGraph.ErroGraph190 => Task.FromResult(Resposta($$$"""{"error":{"message":"{{{MensagemGraph}}}","code":190}}""", "application/json", HttpStatusCode.BadRequest)),
            _ => Task.FromResult(Resposta("isto não é JSON", "text/plain")),
        };
    }

    // Os modos dos metadados e do JWKS falham os de qualquer fornecedor; os outros, o Graph.
    private static bool Visado(ModoGraph modo, Uri? uri) => modo switch
    {
        ModoGraph.Metadados500 or ModoGraph.MetadadosRede or ModoGraph.MetadadosTimeout or ModoGraph.MetadadosPresos => EMetadados(uri),
        ModoGraph.Jwks500 or ModoGraph.JwksRede => EJwks(uri),
        _ => uri?.Host == "graph.facebook.com",
    };

    private static bool EMetadados(Uri? uri) => uri?.AbsolutePath.Contains("/.well-known/openid-configuration", StringComparison.Ordinal) == true;

    private static bool EJwks(Uri? uri) => uri?.Host == "jwks.exemplo.test";

    private static HttpResponseMessage Resposta(string corpo, string tipo, HttpStatusCode estado = HttpStatusCode.OK) =>
        new(estado) { Content = new StringContent(corpo, Encoding.UTF8, tipo) };

    private sealed class Nada : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
