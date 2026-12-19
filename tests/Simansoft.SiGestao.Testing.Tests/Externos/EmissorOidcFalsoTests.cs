using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

using Simansoft.SiGestao.Testing.Externos;

namespace Simansoft.SiGestao.Testing.Tests.Externos;

public sealed class EmissorOidcFalsoTests : IDisposable
{
    private const string Audiencia = "cliente-teste";
    private static readonly Guid Inquilino = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly EmissorOidcFalso _emissor = new();

    public void Dispose() => _emissor.Dispose();

    public static TheoryData<string, string> Fornecedores => new()
    {
        { EmissorOidcFalso.EmissorGoogle, "https://accounts.google.com/.well-known/openid-configuration" },
        { EmissorOidcFalso.EmissorApple, "https://appleid.apple.com/.well-known/openid-configuration" },
        { EmissorOidcFalso.EmissorFacebookLimitado, "https://limited.facebook.com/.well-known/openid-configuration/" },
        { EmissorOidcFalso.EmissorMicrosoft(Inquilino), "https://login.microsoftonline.com/common/v2.0/.well-known/openid-configuration" },
    };

    private static ConfigurationManager<OpenIdConnectConfiguration> Gestor(EmissorOidcFalso emissor, string url) =>
        new(url, new OpenIdConnectConfigurationRetriever(), new HttpDocumentRetriever(new HttpClient(emissor.CriarHandler())));

    private static async Task<TokenValidationResult> ValidarAsync(EmissorOidcFalso emissor, string url, string emissorEsperado, string token)
    {
        var configuracao = await Gestor(emissor, url).GetConfigurationAsync(Ct);
        return await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = emissorEsperado,
            ValidAudience = Audiencia,
            IssuerSigningKeys = configuracao.SigningKeys,
        });
    }

    private HttpClient Cliente() => new(_emissor.CriarHandler());

    private string Prova(string token) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(_emissor.SegredoFacebook), Encoding.UTF8.GetBytes(token)));

    private string AccessTokenApp => $"{_emissor.AppIdFacebook}|{_emissor.SegredoFacebook}";

    private static JsonElement Json(string texto) => JsonDocument.Parse(texto).RootElement.Clone();

    [Theory]
    [MemberData(nameof(Fornecedores))]
    public async Task ValidateTokenAsync_TokenDoEmissorComMetadados_Valido(string emissor, string urlMetadados)
    {
        var token = _emissor.EmitirToken(emissor, Audiencia, "sujeito-1", new Dictionary<string, object>
        {
            ["nonce"] = "nonce-abc",
            ["email_verified"] = true,
        });

        var resultado = await ValidarAsync(_emissor, urlMetadados, emissor, token);

        Assert.True(resultado.IsValid, resultado.Exception?.ToString());
        Assert.Equal("nonce-abc", resultado.Claims["nonce"]);
        Assert.Equal(true, resultado.Claims["email_verified"]);
    }

    [Fact]
    public async Task GetConfigurationAsync_MetadadosMicrosoft_EmissorComModeloDeInquilino()
    {
        var configuracao = await Gestor(_emissor, "https://login.microsoftonline.com/common/v2.0/.well-known/openid-configuration")
            .GetConfigurationAsync(Ct);

        Assert.Equal("https://login.microsoftonline.com/{tenantid}/v2.0", configuracao.Issuer);
    }

    [Fact]
    public async Task ValidateTokenAsync_TokenAssinadoPorOutraChave_Invalido()
    {
        using var outro = new EmissorOidcFalso();
        var token = outro.EmitirToken(EmissorOidcFalso.EmissorGoogle, Audiencia, "s");

        var resultado = await ValidarAsync(_emissor, "https://accounts.google.com/.well-known/openid-configuration", EmissorOidcFalso.EmissorGoogle, token);

        Assert.False(resultado.IsValid);
        Assert.IsAssignableFrom<SecurityTokenInvalidSignatureException>(resultado.Exception);
    }

    [Fact]
    public async Task ValidateTokenAsync_TokenEmitidoHaDuasHoras_Expirado()
    {
        var token = _emissor.EmitirToken(EmissorOidcFalso.EmissorGoogle, Audiencia, "s", emitidoEm: DateTimeOffset.UtcNow.AddHours(-2));

        var resultado = await ValidarAsync(_emissor, "https://accounts.google.com/.well-known/openid-configuration", EmissorOidcFalso.EmissorGoogle, token);

        Assert.False(resultado.IsValid);
        Assert.IsType<SecurityTokenExpiredException>(resultado.Exception);
    }

    [Fact]
    public async Task SendAsync_UrlDesconhecida_Responde404()
    {
        var resposta = await Cliente().GetAsync("https://exemplo.test/nada", Ct);

        Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);
    }

    [Fact]
    public async Task Me_ProvaCorrecta_DevolveIdNomeEEmail()
    {
        var token = _emissor.EmitirTokenFacebook("fb-1", "Maria", "maria@exemplo.test");

        var resposta = await Cliente().GetAsync(
            $"https://graph.facebook.com/v21.0/me?fields=id,name,email&access_token={token}&appsecret_proof={Prova(token)}", Ct);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var json = Json(await resposta.Content.ReadAsStringAsync(Ct));
        Assert.Equal("fb-1", json.GetProperty("id").GetString());
        Assert.Equal("Maria", json.GetProperty("name").GetString());
        Assert.Equal("maria@exemplo.test", json.GetProperty("email").GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Me_ProvaErradaOuAusente_Responde400(bool semProva)
    {
        var token = _emissor.EmitirTokenFacebook("fb-1");
        var sufixo = semProva ? "" : "&appsecret_proof=" + new string('0', 64);

        var resposta = await Cliente().GetAsync($"https://graph.facebook.com/v21.0/me?fields=id&access_token={token}{sufixo}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        Assert.True(Json(await resposta.Content.ReadAsStringAsync(Ct)).TryGetProperty("error", out _));
    }

    [Fact]
    public async Task Me_TokenComIdNoMe_DevolveEsseId()
    {
        var token = _emissor.EmitirTokenFacebook("fb-1", idNoMe: "fb-outro");

        var resposta = await Cliente().GetAsync(
            $"https://graph.facebook.com/v21.0/me?fields=id&access_token={token}&appsecret_proof={Prova(token)}", Ct);

        Assert.Equal("fb-outro", Json(await resposta.Content.ReadAsStringAsync(Ct)).GetProperty("id").GetString());
    }

    private async Task<HttpResponseMessage> DebugAsync(string input, string accessToken) =>
        await Cliente().GetAsync($"https://graph.facebook.com/v21.0/debug_token?input_token={input}&access_token={Uri.EscapeDataString(accessToken)}", Ct);

    [Fact]
    public async Task DebugToken_TokenDaApp_DevolveDadosComIssuedAt()
    {
        var token = _emissor.EmitirTokenFacebook("fb-1");

        var resposta = await DebugAsync(token, AccessTokenApp);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var dados = Json(await resposta.Content.ReadAsStringAsync(Ct)).GetProperty("data");
        Assert.Equal(_emissor.AppIdFacebook, dados.GetProperty("app_id").GetString());
        Assert.True(dados.GetProperty("is_valid").GetBoolean());
        Assert.Equal("fb-1", dados.GetProperty("user_id").GetString());
        Assert.True(dados.TryGetProperty("issued_at", out _));
        Assert.True(dados.TryGetProperty("expires_at", out _));
    }

    [Fact]
    public async Task DebugToken_SegredoErrado_Responde400()
    {
        var token = _emissor.EmitirTokenFacebook("fb-1");

        var resposta = await DebugAsync(token, $"{_emissor.AppIdFacebook}|errado");

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    [Fact]
    public async Task DebugToken_SemEmitidoEm_SemIssuedAt()
    {
        var token = _emissor.EmitirTokenFacebook("fb-1", semEmitidoEm: true);

        var resposta = await DebugAsync(token, AccessTokenApp);

        var dados = Json(await resposta.Content.ReadAsStringAsync(Ct)).GetProperty("data");
        Assert.False(dados.TryGetProperty("issued_at", out _));
    }

    [Fact]
    public async Task DebugToken_TokenDesconhecido_IsValidFalso()
    {
        var resposta = await DebugAsync("desconhecido", AccessTokenApp);

        var dados = Json(await resposta.Content.ReadAsStringAsync(Ct)).GetProperty("data");
        Assert.False(dados.GetProperty("is_valid").GetBoolean());
    }
}
