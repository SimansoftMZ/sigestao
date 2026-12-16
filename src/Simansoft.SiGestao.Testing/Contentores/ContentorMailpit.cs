using System.Text.Json;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Simansoft.SiGestao.Testing.Contentores;

/// <summary>Servidor SMTP de teste (Mailpit); arranca no primeiro pedido e pára com o conjunto. Serve de fixture.</summary>
public sealed class ContentorMailpit : IAsyncDisposable
{
    private const int PortaSmtpInterna = 1025;
    private const int PortaHttpInterna = 8025;

    private readonly Lazy<Task> _arranque;
    private IContainer? _contentor;

    /// <summary>Cria o objecto; o contentor só se constrói no primeiro <see cref="IniciarAsync"/>, para a fixture não exigir Docker a quem não a usa.</summary>
    public ContentorMailpit() => _arranque = new Lazy<Task>(() =>
    {
        _contentor = new ContainerBuilder("axllent/mailpit:v1.35.1")
            .WithPortBinding(PortaSmtpInterna, true)
            .WithPortBinding(PortaHttpInterna, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPath("/livez").ForPort(PortaHttpInterna)))
            .Build();
        return _contentor.StartAsync(CancellationToken.None);
    });

    private IContainer Contentor => _contentor ?? throw new InvalidOperationException("Chame IniciarAsync primeiro.");

    /// <summary>Servidor SMTP.</summary>
    public string Servidor => Contentor.Hostname;

    /// <summary>Porta SMTP no anfitrião.</summary>
    public int PortaSmtp => Contentor.GetMappedPublicPort(PortaSmtpInterna);

    /// <summary>Arranca o contentor, se ainda não arrancou.</summary>
    /// <param name="ct">Cancelamento da espera (não do arranque, que é partilhado).</param>
    /// <returns>A tarefa de arranque.</returns>
    public Task IniciarAsync(CancellationToken ct) => _arranque.Value.WaitAsync(ct);

    /// <summary>Lê todas as mensagens recebidas (todas as páginas da API), da mais recente para a mais antiga.</summary>
    /// <param name="ct">Cancelamento.</param>
    /// <returns>As mensagens.</returns>
    public async Task<IReadOnlyList<MensagemMailpit>> LerMensagensAsync(CancellationToken ct)
    {
        using var http = new HttpClient { BaseAddress = new Uri($"http://{Contentor.Hostname}:{Contentor.GetMappedPublicPort(PortaHttpInterna)}") };
        // A API é paginada (50 por omissão): lê página a página até uma vir vazia. Um envio entre páginas
        // empurra as mensagens uma posição e repete IDs na página seguinte; o conjunto tira-os.
        var ids = new List<string?>();
        var vistos = new HashSet<string?>();
        for (var inicio = 0; ;)
        {
            using var pagina = JsonDocument.Parse(await http.GetStringAsync(new Uri($"/api/v1/messages?start={inicio}&limit=200", UriKind.Relative), ct));
            var resumos = pagina.RootElement.GetProperty("messages");
            if (resumos.GetArrayLength() == 0)
            {
                break;
            }

            inicio += resumos.GetArrayLength();
            ids.AddRange(resumos.EnumerateArray().Select(r => r.GetProperty("ID").GetString()).Where(vistos.Add));
        }

        var mensagens = new List<MensagemMailpit>();
        foreach (var id in ids)
        {
            using var m = JsonDocument.Parse(await http.GetStringAsync(new Uri($"/api/v1/message/{id}", UriKind.Relative), ct));
            var raiz = m.RootElement;
            mensagens.Add(new MensagemMailpit(
                raiz.GetProperty("From").GetProperty("Address").GetString() ?? string.Empty,
                [.. raiz.GetProperty("To").EnumerateArray().Select(t => t.GetProperty("Address").GetString() ?? string.Empty)],
                raiz.GetProperty("Subject").GetString() ?? string.Empty,
                raiz.GetProperty("Text").GetString() ?? string.Empty,
                raiz.GetProperty("HTML").GetString() ?? string.Empty));
        }

        return mensagens;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_arranque.IsValueCreated)
        {
            try
            {
                await _arranque.Value.ConfigureAwait(false);
            }
            catch (Exception)
            {
            }
        }

        if (_contentor is not null)
        {
            await _contentor.DisposeAsync();
        }
    }
}
