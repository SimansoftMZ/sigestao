using System.Text.Json;
using System.Text.RegularExpressions;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Simansoft.SiGestao.Comunidade;

namespace Simansoft.SiGestao.Comunidade.Tests;

/// <summary>Host da Comunidade sobre o <see cref="TestServer"/>, construído por <see cref="Comandos.ConstruirHost"/>.</summary>
public sealed partial class HostComunidade : IAsyncDisposable
{
    private static readonly HashSet<string> Metodos = ["get", "put", "post", "delete", "options", "head", "patch", "trace"];

    private readonly WebApplication _aplicacao;

    private HostComunidade(WebApplication aplicacao)
    {
        _aplicacao = aplicacao;
        Cliente = aplicacao.GetTestClient();
    }

    public HttpClient Cliente { get; }

    public IServiceProvider Servicos => _aplicacao.Services;

    /// <summary>Servidor de teste, para enviar pedidos com a origem e os cabeçalhos à escolha.</summary>
    public TestServer Servidor => _aplicacao.GetTestServer();

    /// <summary>Protector dos bilhetes bearer do host: o que o esquema bearer aceita ou recusa.</summary>
    public ISecureDataFormat<AuthenticationTicket> ProtectorBearer =>
        Servicos.GetRequiredService<IOptionsMonitor<BearerTokenOptions>>().Get(IdentityConstants.BearerScheme).BearerTokenProtector;

    public static async Task<HostComunidade> CriarAsync(
        IReadOnlyDictionary<string, string?>? configuracao = null,
        Action<WebApplication>? mapearExtra = null,
        string? contentRootPath = null,
        string sgbd = Sgbd.PostgreSql,
        string cadeiaLigacao = "Host=ficticio;Database=x",
        Action<IServiceCollection>? configurarServicos = null)
    {
        var construtor = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = contentRootPath });
        construtor.WebHost.UseTestServer();
        construtor.Logging.ClearProviders();
        if (configuracao is not null)
        {
            construtor.Configuration.AddInMemoryCollection(configuracao);
        }

        configurarServicos?.Invoke(construtor.Services);
        var aplicacao = Comandos.ConstruirHost(construtor, sgbd, cadeiaLigacao);
        mapearExtra?.Invoke(aplicacao);
        await aplicacao.StartAsync(TestContext.Current.CancellationToken);
        return new HostComunidade(aplicacao);
    }

    /// <summary>Lê o documento OpenAPI <c>v1</c> servido pelo host.</summary>
    public async Task<JsonDocument> LerDocumentoAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        using var resposta = await Cliente.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), ct);
        Assert.Equal(200, (int)resposta.StatusCode);
        return JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(ct));
    }

    /// <summary>Confere a documentação de cada operação; devolve as falhas (vazio se está tudo conforme).</summary>
    /// <param name="documento">Documento OpenAPI.</param>
    /// <returns>Uma linha por falha, com o método e o caminho.</returns>
    public static IReadOnlyList<string> VerificarDocumentacao(JsonDocument documento)
    {
        var falhas = new List<string>();
        foreach (var caminho in documento.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (var metodo in caminho.Value.EnumerateObject().Where(m => Metodos.Contains(m.Name)))
            {
                VerificarOperacao($"{metodo.Name.ToUpperInvariant()} {caminho.Name}", metodo.Value, falhas);
            }
        }

        return falhas;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Cliente.Dispose();
        await _aplicacao.DisposeAsync();
    }

    [GeneratedRegex(@"^\p{Lu}.+ — \p{Lu}.+$")]
    private static partial Regex PadraoEtiqueta();

    private static void VerificarOperacao(string nome, JsonElement operacao, List<string> falhas)
    {
        if (Texto(operacao, "summary") is null)
        {
            falhas.Add($"{nome}: falta o resumo.");
        }

        if (Texto(operacao, "description") is null)
        {
            falhas.Add($"{nome}: falta a descrição.");
        }

        var etiquetas = operacao.TryGetProperty("tags", out var t) ? t.EnumerateArray().Select(e => e.GetString()!).ToList() : [];
        if (!etiquetas.Any(e => PadraoEtiqueta().IsMatch(e)))
        {
            falhas.Add($"{nome}: falta uma etiqueta «Módulo — Recurso».");
        }

        var estados = new HashSet<int>();
        if (operacao.TryGetProperty("responses", out var respostas))
        {
            foreach (var resposta in respostas.EnumerateObject())
            {
                if (!int.TryParse(resposta.Name, out var estado))
                {
                    continue;
                }

                estados.Add(estado);
                var descricao = Texto(resposta.Value, "description");
                if (descricao is null || descricao == Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(estado))
                {
                    falhas.Add($"{nome}: a resposta {estado} não tem descrição própria.");
                }

                if (estado is >= 400 and < 500
                    && !(resposta.Value.TryGetProperty("content", out var conteudo) && conteudo.TryGetProperty("application/problem+json", out _)))
                {
                    falhas.Add($"{nome}: a resposta {estado} não é application/problem+json.");
                }
            }
        }

        if (!estados.Any(e => e is >= 200 and < 300))
        {
            falhas.Add($"{nome}: falta uma resposta 2xx.");
        }

        var autenticada = operacao.TryGetProperty("security", out _);
        var temEmpresa = operacao.TryGetProperty("parameters", out var parametros)
            && parametros.EnumerateArray().Any(p => Texto(p, "name") == "X-Empresa" && Texto(p, "in") == "header");
        var temCorpo = operacao.TryGetProperty("requestBody", out _);
        int[] esperados =
        [
            .. autenticada || temEmpresa ? [400, 401, 403] : Array.Empty<int>(),
            .. temCorpo ? [400, 415] : Array.Empty<int>(),
        ];
        foreach (var esperado in esperados.Where(e => !estados.Contains(e)))
        {
            falhas.Add($"{nome}: falta a resposta {esperado}.");
        }
    }

    private static string? Texto(JsonElement elemento, string propriedade) =>
        elemento.TryGetProperty(propriedade, out var valor) && valor.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(valor.GetString())
            ? valor.GetString()
            : null;
}
