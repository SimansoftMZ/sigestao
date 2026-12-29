using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Externos;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Api.Tests.Externos;
using Simansoft.SiGestao.Testing.Contentores;
using Simansoft.SiGestao.Testing.Externos;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

// Facebook clássico (fase 12A): debug_token e /me pelo cliente nomeado; nunca associa sozinho nem regista.
public class FacebookTests(ContentoresSgbd contentores)
{
    public enum SemLogin
    {
        ContaConfirmadaComEmailDoGraph,
        SemConta,
    }

    private const string Ip = "203.0.113.81";
    private const string MensagemNaoAssociada = "Esta conta externa não está associada. Entre de outra forma e associe-a, ou registe-se.";
    private const string MensagemRecusado = "O token do fornecedor não foi aceite. Peça um nonce novo e tente de novo.";
    private const string MensagemIndisponivel = "O fornecedor não respondeu. Tente de novo dentro de momentos.";
    private const string MensagemLinkInvalido = "O link de registo é inválido ou expirou.";

    public static IEnumerable<TheoryDataRow<string, SemLogin>> CasosSemLogin => Sgbds.Com(SemLogin.ContaConfirmadaComEmailDoGraph, SemLogin.SemConta);

    public static IEnumerable<TheoryDataRow<string, ModoGraph>> CasosFalhaEntrada => Sgbds.Com(ModoGraph.Erro500, ModoGraph.Rede, ModoGraph.Timeout, ModoGraph.ErroGraph4);

    public static IEnumerable<TheoryDataRow<string, ModoGraph>> CasosFalhaAssociar => Sgbds.Com(ModoGraph.Erro500, ModoGraph.Rede, ModoGraph.Timeout, ModoGraph.CorpoGrande, ModoGraph.ErroGraph4);

    public static IEnumerable<TheoryDataRow<string, ModoGraph>> CasosFalhaOidcLimitado => Sgbds.Com(ModoGraph.Metadados500, ModoGraph.MetadadosRede, ModoGraph.Jwks500, ModoGraph.JwksRede);

    public static IEnumerable<TheoryDataRow<string, bool>> CasosBool => Sgbds.Com(true, false);

    // Ids e emails novos: a base é partilhada.
    private static string NovoId() => Guid.NewGuid().ToString("N");

    private static string NovoEmail() => $"ana-{Guid.NewGuid():N}@exemplo.test";

    // Com «falha», o Graph falha nesse modo (o cliente nomeado leva o handler de prova, que prevalece).
    private async Task<HostApi> CriarAsync(string sgbd, bool autoRegisto = false, bool email = false, ModoGraph? falha = null, bool facebook = true)
    {
        var configuracao = HostApi.ConfiguracaoFormasEntrada
            .Where(p => facebook || !p.Key.StartsWith("Identidade:Externos:Facebook:", StringComparison.Ordinal))
            .ToDictionary(p => p.Key, p => p.Value);
        if (autoRegisto)
        {
            configuracao["Identidade:AutoRegisto"] = "true";
        }

        // O handler de prova segue para o emissor falso do host (metadados e JWKS do Limited Login) quando o pedido não é o visado.
        HostApi? anfitriao = null;
        anfitriao = await HostApi.CriarAsync(
            contentores,
            sgbd,
            falha is { } modo ? s => s.AddHttpClient(ValidadorTokensExternos.NomeCliente).ConfigurePrimaryHttpMessageHandler(() => new HandlerGraphFalhado(anfitriao!.Emissor.CriarHandler()) { Modo = modo }) : null,
            email: email,
            configuracao: configuracao);
        return anfitriao;
    }

    // Põe falhas directamente no contador do IP de teste.
    private static void PorFalhas(HostApi host, int vezes)
    {
        var contador = host.Servicos.GetRequiredService<LimitesPedidos>().FalhasEntrada;
        for (var i = 0; i < vezes; i++)
        {
            contador.Reservar(ChaveIp.De(IPAddress.Parse(Ip)), out _)!.Contar();
        }
    }

    // Com 19 falhas postas, uma falha que contou é a 20.ª e o pedido seguinte responde 429; uma que não contou deixa-o passar (401).
    private static async Task<bool> ContouAsync(HostApi host)
    {
        using var seguinte = await host.EntrarExternoAsync("Google", "token-invalido", "nonce-invalido", Ip);
        Assert.True(seguinte.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.TooManyRequests, $"Estado inesperado: {(int)seguinte.StatusCode}");
        return seguinte.StatusCode == HttpStatusCode.TooManyRequests;
    }

    private static async Task<(Guid Id, string Acesso)> EntrarComSessaoAsync(HostApi host, bool confirmado = false)
    {
        var utilizador = await host.CriarUtilizadorAsync();
        if (confirmado)
        {
            await host.ConfirmarEmailAsync(utilizador.Id);
        }

        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        return (utilizador.Id, acesso);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_FacebookAssociado_Entra(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var id = NovoId();
        var login = await host.GravarLoginExternoAsync(utilizador.Id, "Facebook", chave: id);
        Assert.Null(login.UltimaUtilizacaoEm);
        var nonce = await host.NonceAsync();

        using var resposta = await host.EntrarExternoAsync("Facebook", host.Emissor.EmitirTokenFacebook(id, "Ana", NovoEmail()), nonce);

        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        var acesso = corpo.RootElement.GetProperty("accessToken").GetString()!;
        using var eu = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acesso);
        Assert.Equal(200, (int)eu.StatusCode);
        var gravado = Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id));
        Assert.NotNull(gravado.UltimaUtilizacaoEm);
    }

    [Theory]
    [MemberData(nameof(CasosSemLogin))]
    public async Task EntrarExterno_FacebookSemLogin_NuncaAssociaNemRegista(string sgbd, SemLogin caso)
    {
        await using var host = await CriarAsync(sgbd, autoRegisto: true);
        var email = NovoEmail();
        var id = NovoId();
        var utilizadorId = Guid.Empty;
        if (caso == SemLogin.ContaConfirmadaComEmailDoGraph)
        {
            var utilizador = await host.CriarUtilizadorAsync(email: email);
            await host.ConfirmarEmailAsync(utilizador.Id);
            utilizadorId = utilizador.Id;
        }

        PorFalhas(host, 19);
        var nonce = await host.NonceAsync();

        using var resposta = await host.EntrarExternoAsync("Facebook", host.Emissor.EmitirTokenFacebook(id, "Ana", email), nonce, Ip, "Ana");

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemNaoAssociada);
        Assert.Empty(await host.LerLoginsExternosAsync("Facebook", id));
        if (caso == SemLogin.ContaConfirmadaComEmailDoGraph)
        {
            Assert.Empty(await host.LerLoginsExternosAsync(utilizadorId));
        }

        Assert.Equal(caso == SemLogin.ContaConfirmadaComEmailDoGraph ? 1 : 0, await host.ContarUtilizadoresAsync(email));
        Assert.True(await ContouAsync(host));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_FacebookAntigo_Responde401EConta(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var id = NovoId();
        await host.GravarLoginExternoAsync(utilizador.Id, "Facebook", chave: id);
        PorFalhas(host, 19);
        var nonce = await host.NonceAsync();
        var token = host.Emissor.EmitirTokenFacebook(id, emitidoEm: DateTimeOffset.UtcNow.AddMinutes(-11));

        using var resposta = await host.EntrarExternoAsync("Facebook", token, nonce, Ip);

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemRecusado);
        Assert.Null(Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id)).UltimaUtilizacaoEm);
        Assert.True(await ContouAsync(host));
    }

    [Theory]
    [MemberData(nameof(CasosFalhaEntrada))]
    public async Task EntrarExterno_FacebookIndisponivel_Responde503SemContar(string sgbd, ModoGraph falha)
    {
        await using var host = await CriarAsync(sgbd, falha: falha);
        var utilizador = await host.CriarUtilizadorAsync();
        var id = NovoId();
        await host.GravarLoginExternoAsync(utilizador.Id, "Facebook", chave: id);
        var nonce = await host.NonceAsync();
        var token = host.Emissor.EmitirTokenFacebook(id);

        // A falha do Graph não conta: 21 pedidos do mesmo IP passam o limite de 20 falhas por hora sem nunca dar 429.
        for (var i = 0; i < 21; i++)
        {
            using var resposta = await host.EntrarExternoAsync("Facebook", token, nonce, Ip);
            await HostApi.ConferirProblemaAsync(resposta, 503, MensagemIndisponivel);
        }

        Assert.Null(Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id)).UltimaUtilizacaoEm);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_FacebookErroDoGraph_Responde401ContaEAvisa(string sgbd)
    {
        await using var host = await CriarAsync(sgbd, falha: ModoGraph.ErroGraph190);
        var utilizador = await host.CriarUtilizadorAsync();
        var id = NovoId();
        await host.GravarLoginExternoAsync(utilizador.Id, "Facebook", chave: id);
        PorFalhas(host, 19);
        var nonce = await host.NonceAsync();
        var token = host.Emissor.EmitirTokenFacebook(id);
        var antes = host.Logs.PorNivel.Count;

        using var resposta = await host.EntrarExternoAsync("Facebook", token, nonce, Ip);

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemRecusado);
        var aviso = Assert.Single(host.Logs.AvisosDesde(antes));
        Assert.Matches(@"\b400\b", aviso);
        Assert.Matches(@"\b190\b", aviso);
        string[] proibidos = [HandlerGraphFalhado.MensagemGraph, token, HostApi.SegredoFacebookDeTeste, "graph.facebook.com"];
        Assert.All(host.Logs.Registos, r => Assert.All(proibidos, p => Assert.DoesNotContain(p, $"{r.Mensagem} {r.Excepcao}", StringComparison.Ordinal)));
        Assert.True(await ContouAsync(host));
    }

    [Theory]
    [MemberData(nameof(CasosBool))]
    public async Task Associar_Facebook_Responde201(string sgbd, bool comEmail)
    {
        await using var host = await CriarAsync(sgbd, email: true);
        var (utilizadorId, acesso) = await EntrarComSessaoAsync(host, confirmado: true);
        var id = NovoId();
        var email = NovoEmail();
        var nonce = await host.NonceAsync();

        using var resposta = await host.AssociarLoginExternoAsync(acesso, "Facebook", host.Emissor.EmitirTokenFacebook(id, "Ana", comEmail ? email : null), nonce);

        Assert.Equal(201, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        Assert.Equal("Facebook", corpo.RootElement.GetProperty("fornecedor").GetString());
        var login = Assert.Single(await host.LerLoginsExternosAsync(utilizadorId));
        Assert.Equal("Facebook", login.Fornecedor);
        Assert.Equal(id, Encoding.UTF8.GetString(login.ChaveFornecedor));
        Assert.Equal(comEmail ? email : null, login.Email);
        var ct = TestContext.Current.CancellationToken;
        var aviso = await host.Email!.EsperarAsync(ct).WaitAsync(TimeSpan.FromSeconds(10), ct);
        Assert.Equal("forma-entrada-associada", aviso.Tipo);
        Assert.Contains("Foi associada uma conta Facebook à sua conta.", aviso.Texto, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(CasosFalhaAssociar))]
    public async Task Associar_FacebookIndisponivel_Responde503(string sgbd, ModoGraph falha)
    {
        await using var host = await CriarAsync(sgbd, falha: falha);
        var (utilizadorId, acesso) = await EntrarComSessaoAsync(host);
        var nonce = await host.NonceAsync();

        using var resposta = await host.AssociarLoginExternoAsync(acesso, "Facebook", host.Emissor.EmitirTokenFacebook(NovoId()), nonce);

        await HostApi.ConferirProblemaAsync(resposta, 503, MensagemIndisponivel);
        Assert.Empty(await host.LerLoginsExternosAsync(utilizadorId));
    }

    [Theory]
    [MemberData(nameof(CasosBool))]
    public async Task Concluir_TokenExternoFacebook_Responde400(string sgbd, bool facebookLigado)
    {
        // O token de registo de Facebook nunca é emitido; um forjado (com a chave de protecção) responde 400, também com o Facebook desligado.
        await using var host = await CriarAsync(sgbd, autoRegisto: true, facebook: facebookLigado);
        var email = NovoEmail();
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        var json = JsonSerializer.Serialize(new DadosRegistoExterno(email, "Facebook", NovoId(), "Ana"), ApiJsonContext.Default.DadosRegistoExterno);
        var token = host.Servicos.GetRequiredService<IDataProtectionProvider>().CreateProtector(RegistoEndpoints.PropositoTokenExterno).ToTimeLimitedDataProtector()
            .Protect(json, DateTimeOffset.UtcNow.AddHours(24));
        var pedido = new PedidoConcluirRegisto(token, null, null, "Empresa Nova", "PT", numeroFiscal, "Africa/Maputo");
        using var mensagem = new HttpRequestMessage(HttpMethod.Post, "/v1/seguranca/registo/concluir") { Content = JsonContent.Create(pedido, SiGestaoJsonContext.Default.PedidoConcluirRegisto) };
        mensagem.Headers.Add(IpTeste.Cabecalho, "198.51.100.81");

        using var resposta = await host.Cliente.SendAsync(mensagem, TestContext.Current.CancellationToken);

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemLinkInvalido);
        Assert.Equal(0, await host.ContarUtilizadoresAsync(email));
        Assert.Empty(await host.LerEmpresasAsync("PT", numeroFiscal.ToUpperInvariant()));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Facebook_Logs_SemTokenSegredoNemProva(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var id = NovoId();
        await host.GravarLoginExternoAsync(utilizador.Id, "Facebook", chave: id);
        var bom = host.Emissor.EmitirTokenFacebook(id, "Ana", NovoEmail());
        var antigo = host.Emissor.EmitirTokenFacebook(id, emitidoEm: DateTimeOffset.UtcNow.AddMinutes(-11));
        using var entrada = await host.EntrarExternoAsync("Facebook", bom, await host.NonceAsync());
        Assert.Equal(200, (int)entrada.StatusCode);
        using var recusada = await host.EntrarExternoAsync("Facebook", antigo, await host.NonceAsync());
        Assert.Equal(401, (int)recusada.StatusCode);
        await using var indisponivel = await CriarAsync(sgbd, falha: ModoGraph.Rede);
        var terceiro = indisponivel.Emissor.EmitirTokenFacebook(id);
        using var falhada = await indisponivel.EntrarExternoAsync("Facebook", terceiro, await indisponivel.NonceAsync());
        Assert.Equal(503, (int)falhada.StatusCode);

        string[] proibidos =
        [
            bom, antigo, terceiro, HostApi.SegredoFacebookDeTeste, "1234567890|",
            Prova(bom), Prova(antigo), Prova(terceiro),
        ];
        foreach (var h in new[] { host, indisponivel })
        {
            Assert.NotEmpty(h.Logs.Registos);
            foreach (var (mensagem, excepcao) in h.Logs.Registos)
            {
                var texto = mensagem + excepcao;
                foreach (var proibido in proibidos)
                {
                    Assert.DoesNotContain(proibido, texto, StringComparison.Ordinal);
                }
            }
        }
    }

    // Limited Login (fase 12B): ID token OIDC com nonce; o sub é o id do clássico, por isso dá o mesmo login «Facebook».
    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_FacebookLimitadoComLoginDoClassico_Entra(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var id = NovoId();
        var login = await host.GravarLoginExternoAsync(utilizador.Id, "Facebook", chave: id);
        Assert.Null(login.UltimaUtilizacaoEm);
        var nonce = await host.NonceAsync();

        using var resposta = await host.EntrarExternoAsync("Facebook", host.TokenOidc("FacebookLimitado", nonce, id, NovoEmail()), nonce);

        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        var acesso = corpo.RootElement.GetProperty("accessToken").GetString()!;
        using var eu = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acesso);
        Assert.Equal(200, (int)eu.StatusCode);
        var gravado = Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id));
        Assert.NotNull(gravado.UltimaUtilizacaoEm);
    }

    [Theory]
    [MemberData(nameof(CasosBool))]
    public async Task Associar_FacebookLimitado_Responde201(string sgbd, bool comEmail)
    {
        await using var host = await CriarAsync(sgbd, email: true);
        var (utilizadorId, acesso) = await EntrarComSessaoAsync(host, confirmado: true);
        var id = NovoId();
        var email = NovoEmail();
        var nonce = await host.NonceAsync();

        using var resposta = await host.AssociarLoginExternoAsync(acesso, "Facebook", host.TokenOidc("FacebookLimitado", nonce, id, comEmail ? email : null), nonce);

        Assert.Equal(201, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        Assert.Equal("Facebook", corpo.RootElement.GetProperty("fornecedor").GetString());
        var login = Assert.Single(await host.LerLoginsExternosAsync(utilizadorId));
        Assert.Equal("Facebook", login.Fornecedor);
        Assert.Equal(id, Encoding.UTF8.GetString(login.ChaveFornecedor));
        Assert.Equal(comEmail ? email : null, login.Email);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_FacebookLimitadoSemLogin_NuncaAssociaNemRegista(string sgbd)
    {
        await using var host = await CriarAsync(sgbd, autoRegisto: true);
        var email = NovoEmail();
        var id = NovoId();
        var utilizador = await host.CriarUtilizadorAsync(email: email);
        await host.ConfirmarEmailAsync(utilizador.Id);
        PorFalhas(host, 19);
        var nonce = await host.NonceAsync();

        using var resposta = await host.EntrarExternoAsync("Facebook", host.TokenOidc("FacebookLimitado", nonce, id, email), nonce, Ip, "Ana");

        await HostApi.ConferirProblemaAsync(resposta, 401, MensagemNaoAssociada);
        Assert.Empty(await host.LerLoginsExternosAsync("Facebook", id));
        Assert.Empty(await host.LerLoginsExternosAsync(utilizador.Id));
        Assert.Equal(1, await host.ContarUtilizadoresAsync(email));
        Assert.True(await ContouAsync(host));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task FacebookLimitado_Logs_SemTokenNemNonce(string sgbd)
    {
        await using var host = await CriarAsync(sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var id = NovoId();
        await host.GravarLoginExternoAsync(utilizador.Id, "Facebook", chave: id);
        var nonceBom = await host.NonceAsync();
        var bom = host.TokenOidc("FacebookLimitado", nonceBom, id, NovoEmail());
        var nonceMau = await host.NonceAsync();
        var mau = host.Emissor.EmitirToken(EmissorOidcFalso.EmissorFacebookLimitado, "999", id, new Dictionary<string, object> { ["nonce"] = nonceMau });
        using var entrada = await host.EntrarExternoAsync("Facebook", bom, nonceBom);
        Assert.Equal(200, (int)entrada.StatusCode);
        using var recusada = await host.EntrarExternoAsync("Facebook", mau, nonceMau);
        Assert.Equal(401, (int)recusada.StatusCode);

        string[] proibidos = [bom, mau, nonceBom, nonceMau, HostApi.SegredoFacebookDeTeste];
        Assert.NotEmpty(host.Logs.Registos);
        foreach (var (mensagem, excepcao) in host.Logs.Registos)
        {
            var texto = mensagem + excepcao;
            foreach (var proibido in proibidos)
            {
                Assert.DoesNotContain(proibido, texto, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [MemberData(nameof(CasosFalhaOidcLimitado))]
    public async Task EntrarExterno_FacebookLimitadoComMetadadosOuJwksEmFalha_Responde503SemContar(string sgbd, ModoGraph falha)
    {
        // Host novo por caso: o validador guarda os metadados em cache.
        await using var host = await CriarAsync(sgbd, falha: falha);
        var utilizador = await host.CriarUtilizadorAsync();
        var id = NovoId();
        await host.GravarLoginExternoAsync(utilizador.Id, "Facebook", chave: id);
        var nonce = await host.NonceAsync();

        var token = host.TokenOidc("FacebookLimitado", nonce, id, NovoEmail());

        // Como no clássico: 21 pedidos do mesmo IP sem nunca dar 429.
        for (var i = 0; i < 21; i++)
        {
            using var resposta = await host.EntrarExternoAsync("Facebook", token, nonce, Ip);
            await HostApi.ConferirProblemaAsync(resposta, 503, MensagemIndisponivel);
        }

        Assert.Null(Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id)).UltimaUtilizacaoEm);
    }

    [Theory]
    [MemberData(nameof(CasosFalhaEntrada))]
    public async Task EntrarExterno_FacebookLimitadoComGraphEmFalha_Entra(string sgbd, ModoGraph falha)
    {
        await using var host = await CriarAsync(sgbd, falha: falha);
        var utilizador = await host.CriarUtilizadorAsync();
        var id = NovoId();
        await host.GravarLoginExternoAsync(utilizador.Id, "Facebook", chave: id);
        var nonce = await host.NonceAsync();

        using var resposta = await host.EntrarExternoAsync("Facebook", host.TokenOidc("FacebookLimitado", nonce, id, NovoEmail()), nonce);

        Assert.Equal(200, (int)resposta.StatusCode);
        Assert.NotNull(Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id)).UltimaUtilizacaoEm);
    }

    // O appsecret_proof que o servidor calcula: HMAC-SHA256 do token com o AppSecret, em hexadecimal minúsculo.
    private static string Prova(string token) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(HostApi.SegredoFacebookDeTeste), Encoding.UTF8.GetBytes(token)));
}
