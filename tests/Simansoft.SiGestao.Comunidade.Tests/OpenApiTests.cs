using System.Text.Json;
using System.Text.RegularExpressions;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api;

namespace Simansoft.SiGestao.Comunidade.Tests;

public partial class OpenApiTests
{
    private const string Entrar = "/v1/seguranca/autenticacao/entrar";
    private const string Renovar = "/v1/seguranca/autenticacao/renovar";
    private const string Eu = "/v1/seguranca/eu";
    private const string MudarPalavraPasse = "/v1/seguranca/eu/palavra-passe";

    private static void MapearExtras(WebApplication app)
    {
        Documentar(app.MapGet("/v1/teste/empresa", () => "ok").ExigeEmpresa());
        Documentar(app.MapGet("/v1/teste/permissao", () => "ok").ExigePermissao("Empresa.Alterar"));
    }

    private static void Documentar(RouteHandlerBuilder endpoint) => endpoint
        .WithTags("Teste — Exigências")
        .WithSummary("Endpoint de prova.")
        .WithDescription("Endpoint de prova das exigências do pedido.")
        .Produces<string>(StatusCodes.Status200OK);

    private static JsonElement Operacao(JsonDocument documento, string caminho, string metodo) =>
        documento.RootElement.GetProperty("paths").GetProperty(caminho).GetProperty(metodo);

    private static List<int> Estados(JsonElement operacao) =>
        [.. operacao.GetProperty("responses").EnumerateObject().Select(r => int.Parse(r.Name, System.Globalization.CultureInfo.InvariantCulture)).Order()];

    private static bool TemXEmpresa(JsonElement operacao) =>
        operacao.TryGetProperty("parameters", out var p) && p.EnumerateArray().Any(x => x.GetProperty("name").GetString() == "X-Empresa");

    [GeneratedRegex(@"^/v1/[a-z]+/")]
    private static partial Regex PadraoRota();

    [Fact]
    public async Task Documento_EsquemaBearer_SoNasOperacoesAutenticadas()
    {
        await using var host = await HostComunidade.CriarAsync();

        using var documento = await host.LerDocumentoAsync();

        var bearer = documento.RootElement.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
        Assert.Equal("http", bearer.GetProperty("type").GetString());
        Assert.Equal("bearer", bearer.GetProperty("scheme").GetString());
        Assert.True(Operacao(documento, Eu, "get").TryGetProperty("security", out _));
        Assert.True(Operacao(documento, MudarPalavraPasse, "post").TryGetProperty("security", out _));
        Assert.False(Operacao(documento, Entrar, "post").TryGetProperty("security", out _));
        Assert.False(Operacao(documento, Renovar, "post").TryGetProperty("security", out _));
    }

    [Fact]
    public async Task Documento_XEmpresa_SoNasOperacoesQueExigemEmpresa()
    {
        await using var host = await HostComunidade.CriarAsync(mapearExtra: MapearExtras);

        using var documento = await host.LerDocumentoAsync();

        foreach (var caminho in new[] { "/v1/teste/empresa", "/v1/teste/permissao" })
        {
            var parametro = Operacao(documento, caminho, "get").GetProperty("parameters").EnumerateArray()
                .Single(p => p.GetProperty("name").GetString() == "X-Empresa");
            Assert.Equal("header", parametro.GetProperty("in").GetString());
            Assert.True(parametro.GetProperty("required").GetBoolean());
            Assert.Equal("uuid", parametro.GetProperty("schema").GetProperty("format").GetString());
        }

        Assert.False(TemXEmpresa(Operacao(documento, Entrar, "post")));
        Assert.False(TemXEmpresa(Operacao(documento, Renovar, "post")));
        Assert.False(TemXEmpresa(Operacao(documento, Eu, "get")));
        Assert.False(TemXEmpresa(Operacao(documento, MudarPalavraPasse, "post")));
    }

    [Fact]
    public async Task Documento_TodasAsOperacoes_DocumentadasComAsRespostasQuePodemDar()
    {
        await using var host = await HostComunidade.CriarAsync(mapearExtra: MapearExtras);

        using var documento = await host.LerDocumentoAsync();

        Assert.Empty(HostComunidade.VerificarDocumentacao(documento));
        Assert.Equal([200, 400, 401, 415], Estados(Operacao(documento, Entrar, "post")));
        Assert.Equal([200, 400, 401, 415], Estados(Operacao(documento, Renovar, "post")));
        Assert.Equal([200, 400, 401, 403], Estados(Operacao(documento, Eu, "get")));
        Assert.Equal([200, 400, 401, 403, 409, 415], Estados(Operacao(documento, MudarPalavraPasse, "post")));
    }

    [Fact]
    public async Task Documento_EndpointSemDocumentacao_VerificacaoFalha()
    {
        await using var host = await HostComunidade.CriarAsync(mapearExtra: app => app.MapGet("/v1/teste/sem-documentacao", () => "ok"));

        using var documento = await host.LerDocumentoAsync();

        var falhas = HostComunidade.VerificarDocumentacao(documento);
        Assert.Contains(falhas, f => f.Contains("/v1/teste/sem-documentacao", StringComparison.Ordinal) && f.Contains("resumo", StringComparison.Ordinal));
        Assert.Contains(falhas, f => f.Contains("/v1/teste/sem-documentacao", StringComparison.Ordinal) && f.Contains("descrição", StringComparison.Ordinal));
        Assert.Contains(falhas, f => f.Contains("/v1/teste/sem-documentacao", StringComparison.Ordinal) && f.Contains("etiqueta", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Documento_Dto_TemDescricoesDosComentariosXml()
    {
        await using var host = await HostComunidade.CriarAsync();

        using var documento = await host.LerDocumentoAsync();

        var esquemas = documento.RootElement.GetProperty("components").GetProperty("schemas");
        Assert.Equal("Email do utilizador.", esquemas.GetProperty("PedidoEntrar").GetProperty("properties").GetProperty("email").GetProperty("description").GetString());
        Assert.Contains("Dados do utilizador autenticado", esquemas.GetProperty("RespostaEu").GetProperty("description").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Documento_EndpointComRespostaSemEstado_GeraComChaveDefault()
    {
        await using var host = await HostComunidade.CriarAsync(
            mapearExtra: app =>
            {
                var endpoint = app.MapGet("/v1/teste/default", () => "ok");
                Documentar(endpoint);
                endpoint.WithMetadata(new Microsoft.AspNetCore.Mvc.ProducesDefaultResponseTypeAttribute(typeof(string)));
            });

        using var documento = await host.LerDocumentoAsync();

        Assert.True(Operacao(documento, "/v1/teste/default", "get").GetProperty("responses").TryGetProperty("default", out _));
    }

    [Fact]
    public async Task Documento_ComTokenInvalido_Responde200()
    {
        await using var host = await HostComunidade.CriarAsync();
        using var pedido = new HttpRequestMessage(HttpMethod.Get, new Uri("/openapi/v1.json", UriKind.Relative));
        pedido.Headers.TryAddWithoutValidation("Authorization", "Bearer lixo");

        using var resposta = await host.Cliente.SendAsync(pedido, TestContext.Current.CancellationToken);

        Assert.Equal(200, (int)resposta.StatusCode);
    }

    [Fact]
    public async Task Rotas_DaApi_DebaixoDeV1PorModulo()
    {
        await using var host = await HostComunidade.CriarAsync();

        var rotas = host.Servicos.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(e => e.RoutePattern.RawText!)
            .Where(r => r != "/openapi/{documentName}.json")
            .ToList();
        using var documento = await host.LerDocumentoAsync();

        Assert.NotEmpty(rotas);
        Assert.All(rotas, r => Assert.Matches(PadraoRota(), r));
        Assert.All(documento.RootElement.GetProperty("paths").EnumerateObject(), c => Assert.Matches(PadraoRota(), c.Name));
    }
}
