using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Seguranca;

namespace Simansoft.SiGestao.Api.Tests.Limites;

public class LimitesIpTests
{
    private const string Detalhe = "Demasiados pedidos. Tente de novo mais tarde.";
    private const string DetalheCorpo = "O corpo do pedido é demasiado grande.";
    private const int LimiteDoCorpo = 65_536;

    // Host «sem base»: o contexto aponta para uma base fictícia e nunca é aberto.
    private static async Task<WebApplication> ConstruirAsync(bool autoRegisto = false, IReadOnlyDictionary<string, string?>? configuracao = null, bool kestrel = false)
    {
        var construtor = WebApplication.CreateSlimBuilder();
        // O TestServer ignora o limite do corpo: só o Kestrel prova o 413.
        if (kestrel)
        {
            construtor.WebHost.UseUrls("http://127.0.0.1:0");
        }
        else
        {
            construtor.WebHost.UseTestServer();
        }

        construtor.Logging.ClearProviders();
        if (autoRegisto)
        {
            construtor.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Identidade:AutoRegisto"] = "true" });
        }

        if (configuracao is not null)
        {
            construtor.Configuration.AddInMemoryCollection(configuracao);
        }

        construtor.Services.AddDbContext<ContextoApiTeste>(o => o.UseNpgsql("Host=localhost;Database=sem_ligacao;Username=x;Password=x"));
        construtor.Services.AddSiGestao<ContextoApiTeste>();
        var aplicacao = construtor.Build();
        IpTeste.Usar(aplicacao);
        aplicacao.UseSiGestao();
        var v1 = aplicacao.MapSiGestao();
        v1.MapGet("/teste/publico", () => "ok").AllowAnonymous().RequireRateLimiting("publico");
        v1.MapGet("/teste/autenticado", () => "ok");
        v1.MapGet("/teste/sessao-recente", () => "ok").ExigeSessaoRecente();
        v1.MapGet("/teste/forma-entrada", () => "ok").AllowAnonymous().ExigeFormaEntrada(FormaEntrada.ChaveAcesso);
        v1.MapGet("/teste/corpo-grande", IResult () => throw new BadHttpRequestException("segredo", 413)).AllowAnonymous();
        aplicacao.MapOpenApi().AllowAnonymous();
        await aplicacao.StartAsync(TestContext.Current.CancellationToken);
        return aplicacao;
    }

    private static Task<HttpResponseMessage> RenovarVazioAsync(HttpClient cliente, string? ip) =>
        Pedir(cliente, HttpMethod.Post, "/v1/seguranca/autenticacao/renovar", ip,
            JsonContent.Create(new PedidoRenovar(string.Empty), SiGestaoJsonContext.Default.PedidoRenovar));

    private static Task<HttpResponseMessage> ConfirmarEmailVazioAsync(HttpClient cliente, string? ip) =>
        Pedir(cliente, HttpMethod.Post, "/v1/seguranca/autenticacao/confirmar-email", ip,
            JsonContent.Create(new PedidoConfirmarEmail(Guid.NewGuid(), string.Empty), SiGestaoJsonContext.Default.PedidoConfirmarEmail));

    private static Task<HttpResponseMessage> AceitarConviteVazioAsync(HttpClient cliente, string? ip) =>
        Pedir(cliente, HttpMethod.Post, "/v1/seguranca/convites/aceitar", ip,
            JsonContent.Create(new PedidoAceitarConvite(string.Empty, null, null), SiGestaoJsonContext.Default.PedidoAceitarConvite));

    private static Task<HttpResponseMessage> RecuperarVazioAsync(HttpClient cliente, string? ip) =>
        Pedir(cliente, HttpMethod.Post, "/v1/seguranca/autenticacao/recuperar", ip,
            JsonContent.Create(new PedidoRecuperarPalavraPasse(string.Empty), SiGestaoJsonContext.Default.PedidoRecuperarPalavraPasse));

    private static Task<HttpResponseMessage> RedefinirVazioAsync(HttpClient cliente, string? ip) =>
        Pedir(cliente, HttpMethod.Post, "/v1/seguranca/autenticacao/redefinir", ip,
            JsonContent.Create(new PedidoConcluirRecuperacao(Guid.NewGuid(), string.Empty, string.Empty), SiGestaoJsonContext.Default.PedidoConcluirRecuperacao));

    private static Task<HttpResponseMessage> RegistoVazioAsync(HttpClient cliente, string? ip) =>
        Pedir(cliente, HttpMethod.Post, "/v1/seguranca/registo", ip,
            JsonContent.Create(new PedidoRegisto(string.Empty), SiGestaoJsonContext.Default.PedidoRegisto));

    private static Task<HttpResponseMessage> EntrarAsync(HttpClient cliente, string? ip) =>
        Pedir(cliente, HttpMethod.Post, "/v1/seguranca/autenticacao/entrar", ip,
            JsonContent.Create(new PedidoEntrar("ana@exemplo.test", "qualquer"), SiGestaoJsonContext.Default.PedidoEntrar));

    private static Task<HttpResponseMessage> OpcoesChaveAcessoAsync(HttpClient cliente, string? ip) =>
        Pedir(cliente, HttpMethod.Post, "/v1/seguranca/autenticacao/chave-acesso/opcoes", ip);

    private static Task<HttpResponseMessage> EntrarChaveAcessoAsync(HttpClient cliente, string? ip)
    {
        using var credencial = JsonDocument.Parse("{}");
        return Pedir(cliente, HttpMethod.Post, "/v1/seguranca/autenticacao/chave-acesso", ip,
            JsonContent.Create(new PedidoEntrarChaveAcesso(credencial.RootElement.Clone(), string.Empty), SiGestaoJsonContext.Default.PedidoEntrarChaveAcesso));
    }

    private static Task<HttpResponseMessage> NonceExternoAsync(HttpClient cliente, string? ip) =>
        Pedir(cliente, HttpMethod.Post, "/v1/seguranca/autenticacao/externo/nonce", ip);

    private static Task<HttpResponseMessage> MetodosAsync(HttpClient cliente, string? ip) =>
        Pedir(cliente, HttpMethod.Get, "/v1/seguranca/autenticacao/metodos", ip);

    private static Task<HttpResponseMessage> Pedir(HttpClient cliente, HttpMethod metodo, string rota, string? ip, HttpContent? corpo = null)
    {
        var pedido = new HttpRequestMessage(metodo, rota) { Content = corpo };
        if (ip is not null)
        {
            pedido.Headers.Add(IpTeste.Cabecalho, ip);
        }

        return cliente.SendAsync(pedido, TestContext.Current.CancellationToken);
    }

    private static async Task EsgotarAsync(HttpClient cliente, string? ip)
    {
        for (var i = 0; i < 60; i++)
        {
            using var resposta = await RenovarVazioAsync(cliente, ip);
            Assert.Equal(400, (int)resposta.StatusCode);
        }
    }

    private static async Task<int> EstadoRenovarAsync(HttpClient cliente, string? ip)
    {
        using var resposta = await RenovarVazioAsync(cliente, ip);
        return (int)resposta.StatusCode;
    }

    [Theory]
    [InlineData("renovar")]
    [InlineData("entrar")]
    [InlineData("chave-acesso-opcoes")]
    [InlineData("chave-acesso")]
    [InlineData("nonce-externo")]
    public async Task Autenticacao_61PedidosNoMinuto_Responde429ComRetryAfter(string endpoint)
    {
        await using var aplicacao = await ConstruirAsync();
        var cliente = aplicacao.GetTestClient();
        await EsgotarAsync(cliente, "203.0.113.1");

        using var resposta = endpoint switch
        {
            "renovar" => await RenovarVazioAsync(cliente, "203.0.113.1"),
            "entrar" => await EntrarAsync(cliente, "203.0.113.1"),
            "chave-acesso-opcoes" => await OpcoesChaveAcessoAsync(cliente, "203.0.113.1"),
            "chave-acesso" => await EntrarChaveAcessoAsync(cliente, "203.0.113.1"),
            _ => await NonceExternoAsync(cliente, "203.0.113.1"),
        };

        await HostApi.ConferirProblemaAsync(resposta, 429, Detalhe);
        var espera = resposta.Headers.RetryAfter?.Delta;
        Assert.NotNull(espera);
        Assert.InRange(espera.Value.TotalSeconds, 1, 60);
    }

    [Fact]
    public async Task Autenticacao_ChaveIp_PartilhaOuSepara()
    {
        await using var aplicacao = await ConstruirAsync();
        var cliente = aplicacao.GetTestClient();

        // Mesmo /64.
        await EsgotarAsync(cliente, "2001:db8:1:2::1");
        Assert.Equal(429, await EstadoRenovarAsync(cliente, "2001:db8:1:2:ffff::9"));

        // IPv4 mapeado em IPv6.
        await EsgotarAsync(cliente, "203.0.113.7");
        Assert.Equal(429, await EstadoRenovarAsync(cliente, "::ffff:203.0.113.7"));

        // Sem IP: uma partição única.
        await EsgotarAsync(cliente, null);
        Assert.Equal(429, await EstadoRenovarAsync(cliente, null));

        // Outros endereços não são afectados.
        Assert.Equal(400, await EstadoRenovarAsync(cliente, "198.51.100.1"));
        Assert.Equal(400, await EstadoRenovarAsync(cliente, "2001:db8:1:3::1"));
    }

    [Fact]
    public async Task Publico_11PedidosNoMinuto_Responde429()
    {
        await using var aplicacao = await ConstruirAsync();
        var cliente = aplicacao.GetTestClient();
        for (var i = 0; i < 10; i++)
        {
            using var ok = await Pedir(cliente, HttpMethod.Get, "/v1/teste/publico", "203.0.113.2");
            Assert.Equal(200, (int)ok.StatusCode);
        }

        using var resposta = await Pedir(cliente, HttpMethod.Get, "/v1/teste/publico", "203.0.113.2");

        await HostApi.ConferirProblemaAsync(resposta, 429, Detalhe);
    }

    [Theory]
    [InlineData("entrar")]
    [InlineData("renovar")]
    public async Task Documento_EntrarERenovar_Documentam429(string endpoint)
    {
        await using var aplicacao = await ConstruirAsync();

        using var resposta = await aplicacao.GetTestClient().GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        using var documento = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var r429 = documento.RootElement.GetProperty("paths").GetProperty($"/v1/seguranca/autenticacao/{endpoint}").GetProperty("post").GetProperty("responses").GetProperty("429");
        Assert.True(r429.GetProperty("content").TryGetProperty("application/problem+json", out _));
        Assert.True(r429.GetProperty("headers").TryGetProperty("Retry-After", out _));
    }

    [Fact]
    public async Task Documento_SessaoRecenteEFormaEntrada_Documentam403E404()
    {
        await using var aplicacao = await ConstruirAsync();

        using var resposta = await aplicacao.GetTestClient().GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        using var documento = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var caminhos = documento.RootElement.GetProperty("paths");
        var r403 = caminhos.GetProperty("/v1/teste/sessao-recente").GetProperty("get").GetProperty("responses").GetProperty("403");
        Assert.Contains("sessão recente", r403.GetProperty("description").GetString(), StringComparison.Ordinal);
        var r404 = caminhos.GetProperty("/v1/teste/forma-entrada").GetProperty("get").GetProperty("responses").GetProperty("404");
        Assert.Contains("Esta forma de entrar não está configurada nesta instalação.", r404.GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/v1/teste/autenticado", "Sem acesso à empresa, sem a permissão exigida ou com a palavra-passe temporária por mudar.")]
    [InlineData("/v1/teste/sessao-recente", "Sem acesso à empresa, sem a permissão exigida ou com a palavra-passe temporária por mudar ou sem sessão recente (entrou há mais de 10 minutos).")]
    public async Task Documento_Resposta403_TemOTextoExacto(string rota, string esperado)
    {
        await using var aplicacao = await ConstruirAsync();

        using var resposta = await aplicacao.GetTestClient().GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        using var documento = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var r403 = documento.RootElement.GetProperty("paths").GetProperty(rota).GetProperty("get").GetProperty("responses").GetProperty("403");
        Assert.Equal(esperado, r403.GetProperty("description").GetString());
    }

    [Fact]
    public async Task Documento_Metodos_Documenta()
    {
        await using var aplicacao = await ConstruirAsync();

        using var resposta = await aplicacao.GetTestClient().GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        using var documento = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var operacao = documento.RootElement.GetProperty("paths").GetProperty("/v1/seguranca/autenticacao/metodos").GetProperty("get");
        var respostas = operacao.GetProperty("responses");
        Assert.True(respostas.TryGetProperty("200", out _));
        Assert.True(respostas.GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _));
        Assert.False(operacao.TryGetProperty("security", out _));
    }

    [Fact]
    public async Task Publico_ConfirmarEmail_11oResponde429ENaoGastaAutenticacao()
    {
        await using var aplicacao = await ConstruirAsync();
        var cliente = aplicacao.GetTestClient();
        for (var i = 0; i < 10; i++)
        {
            using var antes = await ConfirmarEmailVazioAsync(cliente, "203.0.113.20");
            Assert.True((int)antes.StatusCode is 400 or 503);
        }

        using var resposta = await ConfirmarEmailVazioAsync(cliente, "203.0.113.20");

        await HostApi.ConferirProblemaAsync(resposta, 429, Detalhe);
        Assert.Equal(400, await EstadoRenovarAsync(cliente, "203.0.113.20"));
    }

    [Fact]
    public async Task Documento_ConfirmacaoEmail_Documenta()
    {
        await using var aplicacao = await ConstruirAsync();

        using var resposta = await aplicacao.GetTestClient().GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        using var documento = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var casos = new (string Caminho, string[] Estados)[]
        {
            ("/v1/seguranca/eu/email/confirmar", ["202", "409", "429", "503"]),
            ("/v1/seguranca/autenticacao/confirmar-email", ["204", "400", "409", "413", "429", "503"]),
        };
        foreach (var (caminho, estados) in casos)
        {
            var respostas = documento.RootElement.GetProperty("paths").GetProperty(caminho).GetProperty("post").GetProperty("responses");
            foreach (var estado in estados)
            {
                Assert.True(respostas.TryGetProperty(estado, out _), $"{caminho}: falta o estado {estado}.");
            }

            Assert.True(respostas.GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _), $"{caminho}: falta o Retry-After.");
        }
    }

    [Fact]
    public async Task Publico_RecuperarERedefinir_PartilhamLimite()
    {
        await using var aplicacao = await ConstruirAsync();
        var cliente = aplicacao.GetTestClient();
        for (var i = 0; i < 5; i++)
        {
            using var recuperar = await RecuperarVazioAsync(cliente, "203.0.113.30");
            Assert.True((int)recuperar.StatusCode is 400 or 503);
            using var redefinir = await RedefinirVazioAsync(cliente, "203.0.113.30");
            Assert.True((int)redefinir.StatusCode is 400 or 503);
        }

        using var resposta = await RecuperarVazioAsync(cliente, "203.0.113.30");

        await HostApi.ConferirProblemaAsync(resposta, 429, Detalhe);
    }

    [Fact]
    public async Task Documento_Recuperacao_Documenta()
    {
        await using var aplicacao = await ConstruirAsync();

        using var resposta = await aplicacao.GetTestClient().GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        using var documento = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var casos = new (string Caminho, string[] Estados)[]
        {
            ("/v1/seguranca/autenticacao/recuperar", ["202", "400", "413", "429", "503"]),
            ("/v1/seguranca/autenticacao/redefinir", ["204", "400", "409", "413", "429", "503"]),
        };
        foreach (var (caminho, estados) in casos)
        {
            var respostas = documento.RootElement.GetProperty("paths").GetProperty(caminho).GetProperty("post").GetProperty("responses");
            foreach (var estado in estados)
            {
                Assert.True(respostas.TryGetProperty(estado, out _), $"{caminho}: falta o estado {estado}.");
            }

            Assert.True(respostas.GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _), $"{caminho}: falta o Retry-After.");
        }
    }

    [Fact]
    public async Task Documento_Convites_Documenta()
    {
        await using var aplicacao = await ConstruirAsync();

        using var resposta = await aplicacao.GetTestClient().GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        using var documento = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var casos = new (string Caminho, string Metodo, string[] Estados)[]
        {
            ("/v1/seguranca/convites", "post", ["200", "201", "400", "404", "409", "429", "503"]),
            ("/v1/seguranca/convites", "get", ["200"]),
            ("/v1/seguranca/convites/{id}", "delete", ["204", "404", "409"]),
            ("/v1/seguranca/convites/{id}/reenviar", "post", ["200", "404", "409", "429", "503"]),
        };
        foreach (var (caminho, metodo, estados) in casos)
        {
            var respostas = documento.RootElement.GetProperty("paths").GetProperty(caminho).GetProperty(metodo).GetProperty("responses");
            foreach (var estado in estados)
            {
                Assert.True(respostas.TryGetProperty(estado, out _), $"{metodo} {caminho}: falta o estado {estado}.");
            }

            if (respostas.TryGetProperty("429", out var r429))
            {
                Assert.True(r429.GetProperty("headers").TryGetProperty("Retry-After", out _), $"{metodo} {caminho}: falta o Retry-After.");
            }
        }

        var convidar = documento.RootElement.GetProperty("paths").GetProperty("/v1/seguranca/convites").GetProperty("post").GetProperty("responses");
        Assert.Contains("RespostaConvite", convidar.GetProperty("201").GetRawText(), StringComparison.Ordinal);
        Assert.Contains("RespostaAcesso", convidar.GetProperty("200").GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Publico_AceitarConvite_11oResponde429()
    {
        await using var aplicacao = await ConstruirAsync();
        var cliente = aplicacao.GetTestClient();
        for (var i = 0; i < 10; i++)
        {
            using var antes = await AceitarConviteVazioAsync(cliente, "203.0.113.40");
            Assert.True((int)antes.StatusCode is 400 or 503);
        }

        using var resposta = await AceitarConviteVazioAsync(cliente, "203.0.113.40");

        await HostApi.ConferirProblemaAsync(resposta, 429, Detalhe);
    }

    [Fact]
    public async Task Documento_AceitarConvite_Documenta()
    {
        await using var aplicacao = await ConstruirAsync();

        using var resposta = await aplicacao.GetTestClient().GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        using var documento = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var aceitar = documento.RootElement.GetProperty("paths").GetProperty("/v1/seguranca/convites/aceitar").GetProperty("post");
        var respostas = aceitar.GetProperty("responses");
        foreach (var estado in new[] { "200", "400", "404", "409", "413", "429", "503" })
        {
            Assert.True(respostas.TryGetProperty(estado, out _), $"Falta o estado {estado}.");
        }

        Assert.True(respostas.GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _));
        Assert.Contains("AccessTokenResponse", respostas.GetProperty("200").GetRawText(), StringComparison.Ordinal);
        Assert.Contains("Segurança — Convites", aceitar.GetProperty("tags").GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Publico_Registo_11oResponde429()
    {
        await using var aplicacao = await ConstruirAsync(autoRegisto: true);
        var cliente = aplicacao.GetTestClient();
        for (var i = 0; i < 10; i++)
        {
            using var antes = await RegistoVazioAsync(cliente, "203.0.113.50");
            Assert.True((int)antes.StatusCode is 400 or 503);
        }

        using var resposta = await RegistoVazioAsync(cliente, "203.0.113.50");

        await HostApi.ConferirProblemaAsync(resposta, 429, Detalhe);
    }

    [Fact]
    public async Task Documento_Registo_Documenta()
    {
        await using var aplicacao = await ConstruirAsync(autoRegisto: true);

        using var resposta = await aplicacao.GetTestClient().GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        using var documento = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var casos = new (string Caminho, string[] Estados)[]
        {
            ("/v1/seguranca/registo", ["202", "400", "413", "429", "503"]),
            ("/v1/seguranca/registo/concluir", ["200", "400", "404", "409", "413", "429"]),
        };
        foreach (var (caminho, estados) in casos)
        {
            var operacao = documento.RootElement.GetProperty("paths").GetProperty(caminho).GetProperty("post");
            var respostas = operacao.GetProperty("responses");
            foreach (var estado in estados)
            {
                Assert.True(respostas.TryGetProperty(estado, out _), $"{caminho}: falta o estado {estado}.");
            }

            Assert.True(respostas.GetProperty("429").GetProperty("headers").TryGetProperty("Retry-After", out _), $"{caminho}: falta o Retry-After.");
            Assert.Contains("Segurança — Registo", operacao.GetProperty("tags").GetRawText(), StringComparison.Ordinal);
        }

        var concluir = documento.RootElement.GetProperty("paths").GetProperty("/v1/seguranca/registo/concluir").GetProperty("post").GetProperty("responses");
        Assert.Contains("AccessTokenResponse", concluir.GetProperty("200").GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Documento_Desligado_SemRegisto()
    {
        await using var aplicacao = await ConstruirAsync();

        using var resposta = await aplicacao.GetTestClient().GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        using var documento = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var caminhos = documento.RootElement.GetProperty("paths");
        Assert.False(caminhos.TryGetProperty("/v1/seguranca/registo", out _));
        Assert.False(caminhos.TryGetProperty("/v1/seguranca/registo/concluir", out _));
    }

    // Espaços antes do «}» até ao tamanho pedido: JSON válido, para só o tamanho contar.
    private static HttpRequestMessage PedidoComCorpo(string rota, string inicio, int bytes, bool chunked = false)
    {
        var conteudo = new ByteArrayContent(Encoding.ASCII.GetBytes(inicio + new string(' ', bytes - inicio.Length - 1) + "}"));
        conteudo.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var pedido = new HttpRequestMessage(HttpMethod.Post, rota) { Content = conteudo };
        pedido.Headers.TransferEncodingChunked = chunked;
        return pedido;
    }

    private static HttpClient ClienteKestrel(WebApplication aplicacao) => new() { BaseAddress = new Uri(aplicacao.Urls.Single()) };

    [Theory]
    [InlineData("autenticacao/entrar", false)]
    [InlineData("autenticacao/entrar", true)]
    [InlineData("registo", false)]
    [InlineData("registo", true)]
    [InlineData("convites/aceitar", false)]
    [InlineData("convites/aceitar", true)]
    public async Task Anonimos_CorpoAcimaDoLimite_Responde413(string rota, bool chunked)
    {
        await using var aplicacao = await ConstruirAsync(autoRegisto: true, kestrel: true);
        using var cliente = ClienteKestrel(aplicacao);
        using var pedido = PedidoComCorpo($"/v1/seguranca/{rota}", "{", LimiteDoCorpo + 1, chunked);

        using var resposta = await cliente.SendAsync(pedido, TestContext.Current.CancellationToken);

        await HostApi.ConferirProblemaAsync(resposta, 413, DetalheCorpo);
    }

    [Fact]
    public async Task Entrar_CorpoNoLimite_NaoResponde413()
    {
        await using var aplicacao = await ConstruirAsync(kestrel: true);
        using var cliente = ClienteKestrel(aplicacao);
        using var pedido = PedidoComCorpo("/v1/seguranca/autenticacao/entrar", """{"email":"","palavraPasse":"" """, LimiteDoCorpo);

        using var resposta = await cliente.SendAsync(pedido, TestContext.Current.CancellationToken);

        await HostApi.ConferirProblemaAsync(resposta, 400, "Indique o email e a palavra-passe.");
    }

    [Fact]
    public async Task Pedido_ExcepcaoComEstado413_RespondeAMesmaMensagem()
    {
        await using var aplicacao = await ConstruirAsync();

        using var resposta = await Pedir(aplicacao.GetTestClient(), HttpMethod.Get, "/v1/teste/corpo-grande", null);

        await HostApi.ConferirProblemaAsync(resposta, 413, DetalheCorpo);
        Assert.DoesNotContain("segredo", await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rotas_AnonimasDoSiGestao_TemLimiteDoCorpo()
    {
        await using var aplicacao = await ConstruirAsync(autoRegisto: true);
        var rotas = aplicacao.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/v1/seguranca/", StringComparison.Ordinal)
                && e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains("GET") != true)
            .ToList();

        var anonimas = rotas.Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null).ToList();

        var caminhos = anonimas.Select(e => e.RoutePattern.RawText!.TrimEnd('/')).ToList();
        Assert.Contains("/v1/seguranca/autenticacao/entrar", caminhos);
        Assert.Contains("/v1/seguranca/registo", caminhos);
        Assert.Contains("/v1/seguranca/convites/aceitar", caminhos);
        Assert.All(anonimas, e => Assert.Equal(LimiteDoCorpo, e.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize));
        var mudar = Assert.Single(rotas, e => e.RoutePattern.RawText == "/v1/seguranca/eu/palavra-passe"
            && e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains("POST"));
        Assert.Null(mudar.Metadata.GetMetadata<IRequestSizeLimitMetadata>());
    }

    [Fact]
    public async Task Metodos_AutenticacaoEsgotada_Responde200()
    {
        await using var aplicacao = await ConstruirAsync();
        var cliente = aplicacao.GetTestClient();
        await EsgotarAsync(cliente, "203.0.113.60");

        using var resposta = await MetodosAsync(cliente, "203.0.113.60");

        Assert.Equal(200, (int)resposta.StatusCode);
    }

    [Fact]
    public async Task Metodos_61PedidosNoMinuto_Responde429ENaoGastaAutenticacao()
    {
        await using var aplicacao = await ConstruirAsync();
        var cliente = aplicacao.GetTestClient();
        for (var i = 0; i < 60; i++)
        {
            using var antes = await MetodosAsync(cliente, "203.0.113.61");
            Assert.Equal(200, (int)antes.StatusCode);
        }

        using var resposta = await MetodosAsync(cliente, "203.0.113.61");

        await HostApi.ConferirProblemaAsync(resposta, 429, Detalhe);
        var espera = resposta.Headers.RetryAfter?.Delta;
        Assert.NotNull(espera);
        Assert.InRange(espera.Value.TotalSeconds, 1, 60);
        Assert.Equal(400, await EstadoRenovarAsync(cliente, "203.0.113.61"));
    }
}
