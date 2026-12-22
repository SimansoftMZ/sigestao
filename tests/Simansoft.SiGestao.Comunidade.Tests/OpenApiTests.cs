using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api;
using Simansoft.SiGestao.Api.Contracts;

namespace Simansoft.SiGestao.Comunidade.Tests;

public partial class OpenApiTests
{
    private const string Entrar = "/v1/seguranca/autenticacao/entrar";
    private const string Renovar = "/v1/seguranca/autenticacao/renovar";
    private const string Eu = "/v1/seguranca/eu";
    private const string Metodos = "/v1/seguranca/autenticacao/metodos";
    private const string MudarPalavraPasse = "/v1/seguranca/eu/palavra-passe";
    private const string MetodosEu = "/v1/seguranca/eu/metodos";
    private const string PedirConfirmacaoEmail = "/v1/seguranca/eu/email/confirmar";
    private const string ConfirmarEmail = "/v1/seguranca/autenticacao/confirmar-email";

    private static readonly int[] EstadosPedirConfirmacao = [202, 400, 401, 403, 409, 429, 503];
    private static readonly int[] EstadosConfirmarEmail = [204, 400, 409, 429, 503];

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
        Assert.True(Operacao(documento, MetodosEu, "get").TryGetProperty("security", out _));
        Assert.True(Operacao(documento, MudarPalavraPasse, "delete").TryGetProperty("security", out _));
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
        Assert.Equal([200, 400, 401, 413, 415, 429], Estados(Operacao(documento, Entrar, "post")));
        Assert.Equal([200, 400, 401, 413, 415, 429], Estados(Operacao(documento, Renovar, "post")));
        Assert.Equal([200, 429], Estados(Operacao(documento, Metodos, "get")));
        Assert.Equal([200, 400, 401, 403], Estados(Operacao(documento, Eu, "get")));
        Assert.Equal([200, 400, 401, 403, 409, 415], Estados(Operacao(documento, MudarPalavraPasse, "post")));
        Assert.Equal([200, 400, 401, 403], Estados(Operacao(documento, MetodosEu, "get")));
        Assert.Equal([200, 400, 401, 403, 409, 415], Estados(Operacao(documento, MudarPalavraPasse, "delete")));
    }

    [Fact]
    public async Task Documento_ChavesAcesso_TemEstadosESecurity()
    {
        await using var host = await HostComunidade.CriarAsync();

        using var documento = await host.LerDocumentoAsync();

        const string ChavesAcesso = "/v1/seguranca/eu/chaves-acesso";
        var casos = new (string Caminho, string Metodo, int[] Estados)[]
        {
            (ChavesAcesso + "/opcoes", "post", [200, 400, 401, 403, 404, 409]),
            (ChavesAcesso, "post", [201, 400, 401, 403, 404, 409, 415, 429]),
            (ChavesAcesso, "get", [200, 400, 401, 403, 404]),
            (ChavesAcesso + "/{id}", "put", [200, 400, 401, 403, 404, 409, 415]),
            (ChavesAcesso + "/{id}", "delete", [200, 400, 401, 403, 404, 409]),
        };
        foreach (var (caminho, metodo, estados) in casos)
        {
            var operacao = Operacao(documento, caminho, metodo);
            Assert.Equal(estados, Estados(operacao));
            Assert.True(operacao.TryGetProperty("security", out _), $"{metodo} {caminho} sem security");
            Assert.False(TemXEmpresa(operacao), $"{metodo} {caminho} com X-Empresa");
        }

        Assert.Empty(HostComunidade.VerificarDocumentacao(documento));
    }

    [Fact]
    public async Task Documento_LoginsExternos_TemEstadosESecurity()
    {
        await using var host = await HostComunidade.CriarAsync();

        using var documento = await host.LerDocumentoAsync();

        const string LoginsExternos = "/v1/seguranca/eu/logins-externos";
        var casos = new (string Caminho, string Metodo, int[] Estados)[]
        {
            (LoginsExternos, "post", [201, 400, 401, 403, 404, 409, 415, 503]),
            (LoginsExternos, "get", [200, 400, 401, 403]),
            (LoginsExternos + "/{id}", "delete", [200, 400, 401, 403, 404, 409]),
        };
        foreach (var (caminho, metodo, estados) in casos)
        {
            var operacao = Operacao(documento, caminho, metodo);
            Assert.Equal(estados, Estados(operacao));
            Assert.True(operacao.TryGetProperty("security", out _), $"{metodo} {caminho} sem security");
            Assert.False(TemXEmpresa(operacao), $"{metodo} {caminho} com X-Empresa");
            Assert.Equal(["Segurança — Logins externos"], operacao.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).ToList());
        }

        Assert.Empty(HostComunidade.VerificarDocumentacao(documento));
    }

    [Theory]
    [InlineData("/v1/seguranca/autenticacao/externo", "O fornecedor externo não respondeu; tente de novo dentro de momentos.")]
    [InlineData("/v1/seguranca/eu/logins-externos", "O fornecedor externo não respondeu; tente de novo dentro de momentos.")]
    [InlineData("/v1/seguranca/convites/aceitar", "O envio de email não está disponível nesta instalação, ou o fornecedor externo não respondeu.")]
    [InlineData(PedirConfirmacaoEmail, "O envio de email não está disponível nesta instalação.")]
    [InlineData("/v1/seguranca/convites", "O envio de email não está disponível nesta instalação.")]
    public async Task Documento_Resposta503_DescreveAsCausasDoEndpoint(string caminho, string descricao)
    {
        await using var host = await HostComunidade.CriarAsync();

        using var documento = await host.LerDocumentoAsync();

        var obtida = Operacao(documento, caminho, "post").GetProperty("responses").GetProperty("503").GetProperty("description").GetString();
        Assert.Equal(descricao, obtida);
    }

    [Fact]
    public async Task Documento_EntrarChaveAcesso_TemEstadosESemSecurity()
    {
        await using var host = await HostComunidade.CriarAsync();

        using var documento = await host.LerDocumentoAsync();

        const string EntrarChaveAcesso = "/v1/seguranca/autenticacao/chave-acesso";
        var casos = new (string Caminho, int[] Estados)[]
        {
            (EntrarChaveAcesso + "/opcoes", [200, 404, 429]),
            (EntrarChaveAcesso, [200, 400, 401, 404, 413, 415, 429]),
            ("/v1/seguranca/autenticacao/externo/nonce", [200, 404, 429]),
            ("/v1/seguranca/autenticacao/externo", [200, 202, 400, 401, 404, 409, 413, 415, 429, 503]),
        };
        foreach (var (caminho, estados) in casos)
        {
            var operacao = Operacao(documento, caminho, "post");
            Assert.Equal(estados, Estados(operacao));
            Assert.False(operacao.TryGetProperty("security", out _), $"post {caminho} com security");
            Assert.Contains("Segurança — Autenticação", operacao.GetProperty("tags").EnumerateArray().Select(t => t.GetString()));
        }

        Assert.Empty(HostComunidade.VerificarDocumentacao(documento));
    }

    [Fact]
    public async Task Documento_ConfirmacaoEmail_TemEstadosEHeaderRetryAfter()
    {
        await using var host = await HostComunidade.CriarAsync();

        using var documento = await host.LerDocumentoAsync();

        Assert.Empty(HostComunidade.VerificarDocumentacao(documento));
        var pedir = Operacao(documento, PedirConfirmacaoEmail, "post");
        var confirmar = Operacao(documento, ConfirmarEmail, "post");
        Assert.All(EstadosPedirConfirmacao, e => Assert.Contains(e, Estados(pedir)));
        Assert.All(EstadosConfirmarEmail, e => Assert.Contains(e, Estados(confirmar)));
        Assert.True(pedir.TryGetProperty("security", out _));
        Assert.False(confirmar.TryGetProperty("security", out _));
        foreach (var operacao in new[] { pedir, confirmar })
        {
            Assert.True(operacao.GetProperty("responses").GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _));
        }
    }

    [Fact]
    public async Task Documento_OperacoesDaInstalacao_TemEtiquetasEEstados()
    {
        await using var host = await HostComunidade.CriarAsync();

        using var documento = await host.LerDocumentoAsync();

        const string Empresas = "/v1/seguranca/empresas";
        const string Utilizadores = "/v1/seguranca/utilizadores";
        var casos = new (string Caminho, string Metodo, int[] Estados, string Etiqueta)[]
        {
            (Empresas, "get", [200, 400, 401, 403], "Segurança — Empresas"),
            (Empresas, "post", [201, 400, 401, 403, 404, 409, 415], "Segurança — Empresas"),
            (Utilizadores, "get", [200, 400, 401, 403], "Segurança — Utilizadores"),
            (Utilizadores, "post", [201, 400, 401, 403, 409, 415], "Segurança — Utilizadores"),
            (Utilizadores + "/{id}", "put", [200, 400, 401, 403, 404, 409, 415], "Segurança — Utilizadores"),
            (Utilizadores + "/{id}/palavra-passe", "put", [200, 400, 401, 403, 404, 409, 415], "Segurança — Utilizadores"),
        };
        foreach (var (caminho, metodo, estados, etiqueta) in casos)
        {
            var operacao = Operacao(documento, caminho, metodo);
            Assert.Equal(estados, Estados(operacao));
            Assert.Equal([etiqueta], operacao.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).ToList());
        }

        Assert.Empty(HostComunidade.VerificarDocumentacao(documento));
    }

    [Fact]
    public async Task Documento_OperacoesDosPerfis_TemEtiquetasEEstados()
    {
        await using var host = await HostComunidade.CriarAsync();

        using var documento = await host.LerDocumentoAsync();

        const string Actual = "/v1/seguranca/empresas/actual";
        const string Permissoes = "/v1/seguranca/permissoes";
        const string Perfis = "/v1/seguranca/perfis";
        var casos = new (string Caminho, string Metodo, int[] Estados, string Etiqueta)[]
        {
            (Actual, "get", [200, 400, 401, 403], "Segurança — Empresas"),
            (Actual, "put", [200, 400, 401, 403, 409, 415], "Segurança — Empresas"),
            (Permissoes, "get", [200, 400, 401, 403], "Segurança — Permissões"),
            (Perfis, "get", [200, 400, 401, 403], "Segurança — Perfis"),
            (Perfis, "post", [201, 400, 401, 403, 409, 415], "Segurança — Perfis"),
            (Perfis + "/{id}", "put", [200, 400, 401, 403, 404, 409, 415], "Segurança — Perfis"),
            (Perfis + "/{id}", "delete", [204, 400, 401, 403, 404, 409], "Segurança — Perfis"),
        };
        foreach (var (caminho, metodo, estados, etiqueta) in casos)
        {
            var operacao = Operacao(documento, caminho, metodo);
            Assert.Equal(estados, Estados(operacao));
            Assert.Equal([etiqueta], operacao.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).ToList());
            Assert.True(TemXEmpresa(operacao), $"{metodo} {caminho} sem X-Empresa");
        }

        Assert.Empty(HostComunidade.VerificarDocumentacao(documento));
    }

    [Fact]
    public async Task Documento_OperacoesDosAcessos_TemEtiquetasEEstados()
    {
        await using var host = await HostComunidade.CriarAsync();

        using var documento = await host.LerDocumentoAsync();

        const string Acessos = "/v1/seguranca/acessos";
        var casos = new (string Caminho, string Metodo, int[] Estados)[]
        {
            (Acessos, "get", [200, 400, 401, 403]),
            (Acessos, "post", [201, 400, 401, 403, 404, 409, 415]),
            (Acessos + "/{id}", "put", [200, 400, 401, 403, 404, 409, 415]),
            (Acessos + "/{id}", "delete", [204, 400, 401, 403, 404, 409]),
            (Acessos + "/{id}/palavra-passe", "put", [204, 400, 401, 403, 404, 409, 415]),
        };
        foreach (var (caminho, metodo, estados) in casos)
        {
            var operacao = Operacao(documento, caminho, metodo);
            Assert.Equal(estados, Estados(operacao));
            Assert.Equal(["Segurança — Acessos"], operacao.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).ToList());
            Assert.True(TemXEmpresa(operacao), $"{metodo} {caminho} sem X-Empresa");
        }

        Assert.Empty(HostComunidade.VerificarDocumentacao(documento));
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

    private static string Descricao400(JsonElement operacao) =>
        operacao.GetProperty("responses").GetProperty("400").GetProperty("description").GetString()!;

    private static List<string?> RequisitosSecurity(JsonElement operacao) =>
        operacao.TryGetProperty("security", out var s)
            ? [.. s.EnumerateArray().Select(r => r.EnumerateObject().Select(p => p.Name).FirstOrDefault())]
            : [];

    [Fact]
    public async Task Documento_RotaPublicaForaDoGrupo_SecurityOpcionalE400E401E403()
    {
        await using var host = await HostComunidade.CriarAsync(mapearExtra: app => Documentar(app.MapGet("/v1/teste/publica", () => "ok")));

        using var documento = await host.LerDocumentoAsync();

        var operacao = Operacao(documento, "/v1/teste/publica", "get");
        Assert.Equal([null, "Bearer"], RequisitosSecurity(operacao).Order().ToList());
        Assert.Equal([200, 400, 401, 403], Estados(operacao));
        var descricao = Descricao400(operacao);
        Assert.Contains("X-Empresa", descricao, StringComparison.Ordinal);
        Assert.DoesNotContain("em falta", descricao, StringComparison.Ordinal);
        var descricao401 = operacao.GetProperty("responses").GetProperty("401").GetProperty("description").GetString()!;
        Assert.Contains("sessão", descricao401, StringComparison.Ordinal);
        Assert.DoesNotContain("inválido", descricao401, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Documento_RotaComAllowAnonymous_SemSecuritySoComRespostaDeSucesso()
    {
        await using var host = await HostComunidade.CriarAsync(mapearExtra: app => Documentar(app.MapGet("/v1/teste/anonima", () => "ok").AllowAnonymous()));

        using var documento = await host.LerDocumentoAsync();

        var operacao = Operacao(documento, "/v1/teste/anonima", "get");
        Assert.False(operacao.TryGetProperty("security", out _));
        Assert.Equal([200], Estados(operacao));
    }

    [Fact]
    public async Task Documento_RotaComPoliticaLambdaSemFallbackPolicy_LevaSecurityE400E401E403()
    {
        await using var host = await HostComunidade.CriarAsync(
            mapearExtra: app => Documentar(app.MapGet("/v1/teste/politica-lambda", () => "ok").RequireAuthorization(p => p.RequireAuthenticatedUser())));

        using var documento = await host.LerDocumentoAsync();

        var operacao = Operacao(documento, "/v1/teste/politica-lambda", "get");
        Assert.True(operacao.TryGetProperty("security", out _));
        Assert.Equal([200, 400, 401, 403], Estados(operacao));
    }

    [Fact]
    public async Task Documento_RotaComPoliticaConcretaSemFallbackPolicy_LevaSecurityE400E401E403()
    {
        await using var host = await HostComunidade.CriarAsync(
            mapearExtra: app => Documentar(app.MapGet("/v1/teste/politica", () => "ok").RequireAuthorization(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())));

        using var documento = await host.LerDocumentoAsync();

        var operacao = Operacao(documento, "/v1/teste/politica", "get");
        Assert.True(operacao.TryGetProperty("security", out _));
        Assert.Equal([200, 400, 401, 403], Estados(operacao));
    }

    [Fact]
    public async Task Documento_RotaComPoliticaSoNosMetadados_LevaSecurityComBearerE400E401E403()
    {
        await using var host = await HostComunidade.CriarAsync(
            mapearExtra: app => Documentar(app.MapGet("/v1/teste/politica-metadados", () => "ok")
                .WithMetadata(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())));

        using var documento = await host.LerDocumentoAsync();

        var operacao = Operacao(documento, "/v1/teste/politica-metadados", "get");
        Assert.Contains("Bearer", RequisitosSecurity(operacao));
        Assert.Equal([200, 400, 401, 403], Estados(operacao));
    }

    [Fact]
    public async Task Documento_RotaComPoliticaSoDeOutroEsquema_SecuritySemBearerCom401E403()
    {
        await using var host = await HostComunidade.CriarAsync(
            mapearExtra: app => Documentar(app.MapGet("/v1/teste/outro-esquema", () => "ok")
                .RequireAuthorization(new AuthorizationPolicyBuilder("Outro").RequireAuthenticatedUser().Build())));

        using var documento = await host.LerDocumentoAsync();

        var operacao = Operacao(documento, "/v1/teste/outro-esquema", "get");
        Assert.DoesNotContain("Bearer", RequisitosSecurity(operacao));
        Assert.Contains(401, Estados(operacao));
        Assert.Contains(403, Estados(operacao));
    }

    [Fact]
    public async Task Documento_RotaSemMetadadosComFallbackPolicyDeOutroEsquema_SecuritySemBearerCom401E403()
    {
        await using var host = await HostComunidade.CriarAsync(
            mapearExtra: app =>
            {
                Documentar(app.MapGet("/v1/teste/fallback-outro", () => "ok"));
                Documentar(app.MapGet("/v1/teste/fallback-exigencia", () => "ok").ExigeEmpresa());
            },
            configurarServicos: s =>
            {
                s.AddAuthentication().AddCookie("Outro");
                s.AddAuthorizationBuilder().SetFallbackPolicy(new AuthorizationPolicyBuilder("Outro").RequireAuthenticatedUser().Build());
            });

        using var documento = await host.LerDocumentoAsync();

        var operacao = Operacao(documento, "/v1/teste/fallback-outro", "get");
        Assert.DoesNotContain("Bearer", RequisitosSecurity(operacao));
        Assert.Contains(401, Estados(operacao));
        Assert.Contains(403, Estados(operacao));
        // Com exigências nos metadados, o AuthorizationMiddleware não aplica a FallbackPolicy.
        Assert.Contains("Bearer", RequisitosSecurity(Operacao(documento, "/v1/teste/fallback-exigencia", "get")));
        Assert.Contains("Bearer", RequisitosSecurity(Operacao(documento, "/v1/seguranca/eu", "get")));
    }

    [Fact]
    public async Task Documento_ExigeEmpresaComQueryXEmpresa_QueryNaoObrigatoriaECabecalhoObrigatorio()
    {
        await using var host = await HostComunidade.CriarAsync(
            mapearExtra: app => Documentar(app.MapGet("/v1/teste/empresa-query", ([FromQuery(Name = "X-Empresa")] string? empresa) => empresa).ExigeEmpresa()));

        using var documento = await host.LerDocumentoAsync();

        var parametros = Operacao(documento, "/v1/teste/empresa-query", "get").GetProperty("parameters").EnumerateArray()
            .Where(p => p.GetProperty("name").GetString() == "X-Empresa")
            .ToList();
        var query = Assert.Single(parametros, p => p.GetProperty("in").GetString() == "query");
        Assert.False(query.TryGetProperty("required", out var obrigatoria) && obrigatoria.GetBoolean());
        var cabecalho = Assert.Single(parametros, p => p.GetProperty("in").GetString() == "header");
        Assert.True(cabecalho.GetProperty("required").GetBoolean());
    }

    [Fact]
    public async Task Documento_RotaSemAutorizacaoComFallbackPolicy_LevaSecurityE401E403()
    {
        await using var host = await HostComunidade.CriarAsync(
            mapearExtra: app => Documentar(app.MapGet("/v1/teste/fallback", () => "ok")),
            configurarServicos: s => s.AddAuthorizationBuilder().SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()));

        using var documento = await host.LerDocumentoAsync();

        var operacao = Operacao(documento, "/v1/teste/fallback", "get");
        Assert.True(operacao.TryGetProperty("security", out _));
        Assert.Contains(401, Estados(operacao));
        Assert.Contains(403, Estados(operacao));
    }

    [Fact]
    public async Task Documento_ExigeEmpresaComCabecalhoJaDeclarado_UmSoParametroObrigatorio()
    {
        await using var host = await HostComunidade.CriarAsync(
            mapearExtra: app => Documentar(app.MapGet("/v1/teste/empresa-declarada", ([FromHeader(Name = "X-Empresa")] string? empresa) => empresa).ExigeEmpresa()));

        using var documento = await host.LerDocumentoAsync();

        AssertUnicoXEmpresaObrigatorio(documento, "/v1/teste/empresa-declarada");
    }

    [Fact]
    public async Task Documento_ExigeEmpresaComCabecalhoEmOutraCaixa_UmSoParametroObrigatorio()
    {
        await using var host = await HostComunidade.CriarAsync(
            mapearExtra: app => Documentar(app.MapGet("/v1/teste/empresa-minuscula", ([FromHeader(Name = "x-empresa")] string? empresa) => empresa).ExigeEmpresa()));

        using var documento = await host.LerDocumentoAsync();

        AssertUnicoXEmpresaObrigatorio(documento, "/v1/teste/empresa-minuscula");
    }

    private static void AssertUnicoXEmpresaObrigatorio(JsonDocument documento, string caminho)
    {
        var parametros = Operacao(documento, caminho, "get").GetProperty("parameters").EnumerateArray()
            .Where(p => string.Equals(p.GetProperty("name").GetString(), "X-Empresa", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.True(Assert.Single(parametros).GetProperty("required").GetBoolean());
    }

    [Fact]
    public async Task Documento_MudarPalavraPasse_Descricao409FalaDaConta()
    {
        await using var host = await HostComunidade.CriarAsync();

        using var documento = await host.LerDocumentoAsync();

        var descricao = Operacao(documento, MudarPalavraPasse, "post").GetProperty("responses").GetProperty("409").GetProperty("description").GetString();
        Assert.Contains("conta", descricao, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Documento_EndpointSemEmpresaComCorpo_Descricao400FalaDoXEmpresaSemEmFaltaEDoCorpo()
    {
        await using var host = await HostComunidade.CriarAsync();

        using var documento = await host.LerDocumentoAsync();

        var descricao = Descricao400(Operacao(documento, MudarPalavraPasse, "post"));
        Assert.Contains("X-Empresa", descricao, StringComparison.Ordinal);
        Assert.DoesNotContain("em falta", descricao, StringComparison.Ordinal);
        Assert.Contains("corpo", descricao, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Documento_EndpointSemEmpresaESemCorpo_Descricao400FalaDoXEmpresaSemEmFaltaNemCorpo()
    {
        await using var host = await HostComunidade.CriarAsync();

        using var documento = await host.LerDocumentoAsync();

        var descricao = Descricao400(Operacao(documento, Eu, "get"));
        Assert.Contains("X-Empresa", descricao, StringComparison.Ordinal);
        Assert.DoesNotContain("em falta", descricao, StringComparison.Ordinal);
        Assert.DoesNotContain("corpo", descricao, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Documento_EndpointComEmpresaESemCorpo_Descricao400FalaDoXEmpresaENaoDoCorpo()
    {
        await using var host = await HostComunidade.CriarAsync(mapearExtra: MapearExtras);

        using var documento = await host.LerDocumentoAsync();

        var descricao = Descricao400(Operacao(documento, "/v1/teste/empresa", "get"));
        Assert.Contains("X-Empresa", descricao, StringComparison.Ordinal);
        Assert.Contains("em falta", descricao, StringComparison.Ordinal);
        Assert.DoesNotContain("corpo", descricao, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Documento_EndpointComEmpresaECorpo_Descricao400FalaDosDois()
    {
        await using var host = await HostComunidade.CriarAsync(
            mapearExtra: app => Documentar(app.MapPost("/v1/teste/empresa-corpo", (PedidoEntrar pedido) => pedido.Email).ExigeEmpresa()));

        using var documento = await host.LerDocumentoAsync();

        var descricao = Descricao400(Operacao(documento, "/v1/teste/empresa-corpo", "post"));
        Assert.Contains("X-Empresa", descricao, StringComparison.Ordinal);
        Assert.Contains("corpo", descricao, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(409)]
    [InlineData(413)]
    [InlineData(415)]
    [InlineData(422)]
    [InlineData(500)]
    public async Task Documento_EstadoSemTextoProprio_GanhaDescricaoGenerica(int estado)
    {
        await using var host = await HostComunidade.CriarAsync(
            mapearExtra: app => Documentar(app.MapGet("/v1/teste/problema", () => "ok").ProducesProblem(estado)));

        using var documento = await host.LerDocumentoAsync();

        Assert.Empty(HostComunidade.VerificarDocumentacao(documento));
    }

    [Fact]
    public async Task Documento_Estado409SemTextoProprio_DescricaoNaoFalaDaConta()
    {
        await using var host = await HostComunidade.CriarAsync(
            mapearExtra: app => Documentar(app.MapGet("/v1/teste/conflito", () => "ok").ProducesProblem(StatusCodes.Status409Conflict)));

        using var documento = await host.LerDocumentoAsync();

        var descricao = Operacao(documento, "/v1/teste/conflito", "get").GetProperty("responses").GetProperty("409").GetProperty("description").GetString();
        Assert.DoesNotContain("conta", descricao, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Documento_ComBilheteBearerValidoSemIdentificadoresDaSessao_Responde200()
    {
        await using var host = await HostComunidade.CriarAsync();
        var bilhete = new AuthenticationTicket(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim("a", "b")], "x")),
            new AuthenticationProperties { ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1) },
            IdentityConstants.BearerScheme);
        using var pedido = new HttpRequestMessage(HttpMethod.Get, new Uri("/openapi/v1.json", UriKind.Relative));
        pedido.Headers.Authorization = new("Bearer", host.ProtectorBearer.Protect(bilhete));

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
