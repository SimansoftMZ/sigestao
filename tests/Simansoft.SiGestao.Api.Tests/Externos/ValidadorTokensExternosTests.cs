using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

using Simansoft.SiGestao.Api.Externos;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Testing.Externos;

namespace Simansoft.SiGestao.Api.Tests.Externos;

// Unitários, sem SGBD nem rede: o emissor falso serve os metadados e o JWKS pelo cliente HTTP nomeado.
public sealed class ValidadorTokensExternosTests
{
    public enum TokenMau
    {
        OutraChave,
        EmissorDeOutroFornecedor,
        AudienciaForaDaLista,
        Expirado,
        SemNonce,
        NonceDeOutroPedido,
    }

    public enum NonceMau
    {
        Expirado,
        Alterado,
        DeOutroProposito,
    }

    public enum MicrosoftIncompleta
    {
        SemTid,
        SemOid,
        TidNaoGuid,
        OidNaoGuid,
    }

    public enum EmailMau
    {
        Ausente,
        Vazio,
        Com257Caracteres,
        ComU0000,
        NaoTexto,
    }

    public enum FacebookMau
    {
        EmitidoHa10Minutos,
        EmitidoDaqui6Minutos,
        OutraApp,
        SemIssuedAt,
        IdDiferenteNoMe,
        TokenDesconhecido,
        SegredoErradoNaConfiguracao,
        JsonInvalido,
        IdComU0000,
        IdCom1025Bytes,
    }

    public enum LimitadoMau
    {
        AudienciaDeOutraApp,
        EmissorDaGoogle,
        Expirado,
        SemNonce,
        NonceDeOutroPedido,
        OutraChave,
        AlgNone,
        Hs256ComChaveQualquer,
        AssinaturaTruncada,
    }

    public enum GraphFalha
    {
        Erro500,
        Rede,
        Timeout,
        CorpoGrande,
    }

    private const string OutroInquilino = "33333333-3333-3333-3333-333333333333";
    private const string InquilinoContasPessoais = "9188040d-6c67-4c5b-b112-36a304b66dad";

    private sealed class Cenario : IDisposable
    {
        public Cenario(IReadOnlyDictionary<string, string?>? configuracao = null)
        {
            var configuracaoFinal = new ConfigurationBuilder().AddInMemoryCollection(configuracao ?? HostApi.ConfiguracaoFormasEntrada).Build();
            var servicos = new ServiceCollection();
            Graph = new HandlerGraphFalhado(Emissor.CriarHandler());
            // O limite e o timeout do cliente de produção (AddSiGestao) provam-se no FacebookTests; aqui repetem-se para o corpo grande falhar como lá.
            servicos.AddHttpClient(ValidadorTokensExternos.NomeCliente)
                .ConfigureHttpClient(c =>
                {
                    c.Timeout = TimeSpan.FromSeconds(10);
                    c.MaxResponseContentBufferSize = 256 * 1024;
                })
                .ConfigurePrimaryHttpMessageHandler(() => Graph)
                .RemoveAllLoggers();
            servicos.AddLogging(l => l.SetMinimumLevel(LogLevel.Trace).AddProvider(Logs));
            Servicos = servicos.BuildServiceProvider();
            // Pelo ActivatorUtilities: o que o construtor pedir a mais (o logger) vem dos serviços.
            Validador = ActivatorUtilities.CreateInstance<ValidadorTokensExternos>(
                Servicos,
                OpcoesIdentidade.Ler(configuracaoFinal),
                Servicos.GetRequiredService<IHttpClientFactory>(),
                Protecao,
                new RegistoUsoUnico(TimeProvider.System, NullLogger<RegistoUsoUnico>.Instance),
                Relogio);
        }

        // Instante fixo, em segundos inteiros, para as margens do issued_at serem exactas.
        public RelogioAjustavel Relogio { get; } = new() { Agora = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()) };

        public EmissorOidcFalso Emissor { get; } = new() { SegredoFacebook = HostApi.SegredoFacebookDeTeste };

        public HandlerGraphFalhado Graph { get; }

        public LogsCapturados Logs { get; } = new();

        public List<string> Avisos => [.. Logs.PorNivel.Where(r => r.Nivel == LogLevel.Warning).Select(r => r.Mensagem)];

        public IDataProtectionProvider Protecao { get; } = new EphemeralDataProtectionProvider();

        public ServiceProvider Servicos { get; }

        public ValidadorTokensExternos Validador { get; }

        public string Nonce() => ValidadorTokensExternos.EmitirNonce(Protecao);

        public Task<IdentidadeExterna?> ValidarAsync(string fornecedor, string token, string nonce, CancellationToken? ct = null)
        {
            Assert.True(ValidadorTokensExternos.TentarFornecedor(fornecedor, out var forma));
            return Validador.ValidarAsync(forma, token, nonce, ct ?? TestContext.Current.CancellationToken);
        }

        public string TokenFacebook(string id, string? email = "ana@exemplo.test", TimeSpan? ha = null, string? appId = null, bool semEmitidoEm = false, string? idNoMe = null) =>
            Emissor.EmitirTokenFacebook(id, "Ana", email, appId, Relogio.GetUtcNow() - (ha ?? TimeSpan.Zero), semEmitidoEm, idNoMe);

        public string Token(string fornecedor, string nonce, string sub = "sub-123", string? email = "ana@exemplo.test", IReadOnlyDictionary<string, object>? afirmacoes = null) =>
            HostApi.TokenOidc(Emissor, fornecedor, nonce, sub, email, afirmacoes);

        public void Dispose()
        {
            Servicos.Dispose();
            Emissor.Dispose();
        }
    }

    private static Dictionary<string, string?> ConfiguracaoSem(string prefixo) =>
        HostApi.ConfiguracaoFormasEntrada.Where(e => !e.Key.StartsWith(prefixo, StringComparison.Ordinal)).ToDictionary(e => e.Key, e => e.Value);

    private static string HexSha256(string texto) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));

    private static string AdulterarMeio(string texto)
    {
        var meio = texto.Length / 2;
        return texto[..meio] + (texto[meio] == 'A' ? 'B' : 'A') + texto[(meio + 1)..];
    }

    // Nonce forjado com o propósito dado e o tempo dado (negativo = já expirado); não mexe em relógios (#143).
    private static string ForjarNonce(IDataProtectionProvider protecao, string proposito, TimeSpan validade) =>
        protecao.CreateProtector(proposito).ToTimeLimitedDataProtector().Protect("nonce-forjado", DateTimeOffset.UtcNow.Add(validade));

    private static Dictionary<string, object> Claims(string nonce, params (string Chave, object Valor)[] extras)
    {
        var claims = new Dictionary<string, object> { ["nonce"] = nonce };
        foreach (var (chave, valor) in extras)
        {
            claims[chave] = valor;
        }

        return claims;
    }

    [Theory]
    [InlineData("Google")]
    [InlineData("Apple")]
    [InlineData("Microsoft")]
    public async Task ValidarAsync_TokenValido_DevolveChaveEEmail(string fornecedor)
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var oid = Guid.NewGuid().ToString("D");
        var token = c.Token(fornecedor, nonce, afirmacoes: fornecedor == "Microsoft" ? Claims(nonce, ("oid", oid)) : null);

        var identidade = await c.ValidarAsync(fornecedor, token, nonce);

        Assert.NotNull(identidade);
        Assert.Equal(fornecedor, identidade.Fornecedor);
        Assert.Equal(fornecedor == "Microsoft" ? $"{HostApi.InquilinoMicrosoftDeTeste}:{oid}" : "sub-123", identidade.Chave);
        Assert.Equal("ana@exemplo.test", identidade.Email);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ValidarAsync_NonceEmSha256Hex_Aceita(bool maiusculas)
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var hash = maiusculas ? HexSha256(nonce).ToUpperInvariant() : HexSha256(nonce);

        var identidade = await c.ValidarAsync("Apple", c.Token("Apple", hash), nonce);

        Assert.NotNull(identidade);
    }

    [Theory]
    [InlineData(TokenMau.OutraChave)]
    [InlineData(TokenMau.EmissorDeOutroFornecedor)]
    [InlineData(TokenMau.AudienciaForaDaLista)]
    [InlineData(TokenMau.Expirado)]
    [InlineData(TokenMau.SemNonce)]
    [InlineData(TokenMau.NonceDeOutroPedido)]
    public async Task ValidarAsync_TokenInvalido_Nulo(TokenMau defeito)
    {
        using var c = new Cenario();
        using var outroEmissor = new EmissorOidcFalso();
        var nonce = c.Nonce();
        var token = defeito switch
        {
            TokenMau.OutraChave => HostApi.TokenOidc(outroEmissor, "Google", nonce, "sub-123", "ana@exemplo.test"),
            TokenMau.EmissorDeOutroFornecedor => c.Emissor.EmitirToken(EmissorOidcFalso.EmissorApple, "google-web.apps.googleusercontent.com", "sub-123", Claims(nonce)),
            TokenMau.AudienciaForaDaLista => c.Emissor.EmitirToken(EmissorOidcFalso.EmissorGoogle, "outra-audiencia", "sub-123", Claims(nonce)),
            // O token forja-se com a emissão no passado (exp = emissão + 1 h); o relógio não se adianta (#143).
            TokenMau.Expirado => c.Emissor.EmitirToken(EmissorOidcFalso.EmissorGoogle, "google-web.apps.googleusercontent.com", "sub-123", Claims(nonce), DateTimeOffset.UtcNow.AddHours(-2)),
            TokenMau.SemNonce => c.Emissor.EmitirToken(EmissorOidcFalso.EmissorGoogle, "google-web.apps.googleusercontent.com", "sub-123"),
            _ => c.Token("Google", c.Nonce()),
        };

        Assert.Null(await c.ValidarAsync("Google", token, nonce));
    }

    [Theory]
    [InlineData(NonceMau.Expirado)]
    [InlineData(NonceMau.Alterado)]
    [InlineData(NonceMau.DeOutroProposito)]
    public async Task ValidarAsync_NonceInvalido_Nulo(NonceMau defeito)
    {
        using var c = new Cenario();
        var nonce = defeito switch
        {
            NonceMau.Expirado => ForjarNonce(c.Protecao, ValidadorTokensExternos.PropositoNonce, TimeSpan.FromMinutes(-1)),
            NonceMau.Alterado => AdulterarMeio(c.Nonce()),
            _ => ForjarNonce(c.Protecao, "Outro.Proposito", TimeSpan.FromMinutes(10)),
        };

        // O token é válido e leva o mesmo nonce: só o nonce falha.
        Assert.Null(await c.ValidarAsync("Google", c.Token("Google", nonce), nonce));
    }

    [Fact]
    public async Task ValidarAsync_NonceReutilizado_Nulo()
    {
        using var c = new Cenario();
        var nonce = c.Nonce();

        Assert.NotNull(await c.ValidarAsync("Google", c.Token("Google", nonce), nonce));
        Assert.Null(await c.ValidarAsync("Google", c.Token("Google", nonce), nonce));
    }

    [Fact]
    public async Task ValidarAsync_TokenRecusado_NaoGastaNonce()
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var mau = c.Emissor.EmitirToken(EmissorOidcFalso.EmissorGoogle, "outra-audiencia", "sub-123", Claims(nonce));

        Assert.Null(await c.ValidarAsync("Google", mau, nonce));
        Assert.NotNull(await c.ValidarAsync("Google", c.Token("Google", nonce), nonce));
    }

    [Fact]
    public async Task ValidarAsync_MicrosoftInquilinoForaDaLista_Nulo()
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var token = c.Token("Microsoft", nonce, afirmacoes: Claims(nonce, ("tid", OutroInquilino)));

        Assert.Null(await c.ValidarAsync("Microsoft", token, nonce));
    }

    [Fact]
    public async Task ValidarAsync_MicrosoftSemLista_AceitaQualquerInquilino()
    {
        using var c = new Cenario(ConfiguracaoSem("Identidade:Externos:Microsoft:Inquilinos"));
        var nonce = c.Nonce();
        var oid = Guid.NewGuid().ToString("D");
        var token = c.Token("Microsoft", nonce, afirmacoes: Claims(nonce, ("tid", InquilinoContasPessoais), ("oid", oid)));

        var identidade = await c.ValidarAsync("Microsoft", token, nonce);

        Assert.NotNull(identidade);
        Assert.Equal($"{InquilinoContasPessoais}:{oid}", identidade.Chave);
    }

    [Fact]
    public async Task ValidarAsync_MicrosoftIssDeOutroTid_Nulo()
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var claims = Claims(nonce, ("tid", HostApi.InquilinoMicrosoftDeTeste), ("oid", Guid.NewGuid().ToString("D")));
        var token = c.Emissor.EmitirToken(EmissorOidcFalso.EmissorMicrosoft(Guid.Parse(OutroInquilino)), HostApi.ClientIdMicrosoftDeTeste, "sub-123", claims);

        Assert.Null(await c.ValidarAsync("Microsoft", token, nonce));
    }

    [Theory]
    [InlineData(MicrosoftIncompleta.SemTid)]
    [InlineData(MicrosoftIncompleta.SemOid)]
    [InlineData(MicrosoftIncompleta.TidNaoGuid)]
    [InlineData(MicrosoftIncompleta.OidNaoGuid)]
    public async Task ValidarAsync_MicrosoftSemTidOuOid_Nulo(MicrosoftIncompleta defeito)
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var claims = new Dictionary<string, object> { ["nonce"] = nonce };
        if (defeito != MicrosoftIncompleta.SemTid)
        {
            claims["tid"] = defeito == MicrosoftIncompleta.TidNaoGuid ? "nao-e-guid" : HostApi.InquilinoMicrosoftDeTeste;
        }

        if (defeito != MicrosoftIncompleta.SemOid)
        {
            claims["oid"] = defeito == MicrosoftIncompleta.OidNaoGuid ? "nao-e-guid" : Guid.NewGuid().ToString("D");
        }

        var token = c.Emissor.EmitirToken(EmissorOidcFalso.EmissorMicrosoft(Guid.Parse(HostApi.InquilinoMicrosoftDeTeste)), HostApi.ClientIdMicrosoftDeTeste, "sub-123", claims);

        Assert.Null(await c.ValidarAsync("Microsoft", token, nonce));
    }

    [Fact]
    public async Task ValidarAsync_SubComU0000_Nulo()
    {
        using var c = new Cenario();
        var nonce = c.Nonce();

        Assert.Null(await c.ValidarAsync("Google", c.Token("Google", nonce, sub: "abc\0def"), nonce));
    }

    [Theory]
    [InlineData(1024, true)]
    [InlineData(1025, false)]
    public async Task ValidarAsync_SubPeloTamanhoEmBytes_AceitaAteMil24(int tamanho, bool aceite)
    {
        using var c = new Cenario();
        var nonce = c.Nonce();

        var identidade = await c.ValidarAsync("Google", c.Token("Google", nonce, sub: new string('a', tamanho)), nonce);

        Assert.Equal(aceite, identidade is not null);
    }

    [Theory]
    [InlineData(512, true)]
    [InlineData(513, false)]
    public async Task ValidarAsync_SubMultibyte_AceitaAteMil24Bytes(int caracteres, bool aceite)
    {
        using var c = new Cenario();
        var nonce = c.Nonce();

        // 'é' ocupa 2 bytes em UTF-8: 512 caracteres = 1024 bytes.
        var identidade = await c.ValidarAsync("Google", c.Token("Google", nonce, sub: new string('é', caracteres)), nonce);

        Assert.Equal(aceite, identidade is not null);
    }

    [Fact]
    public async Task ValidarAsync_NonceEmSimultaneo_SoUmaChamadaGanha()
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var tokens = Enumerable.Range(0, 16).Select(_ => c.Token("Google", nonce)).ToList();

        var resultados = await Task.WhenAll(tokens.Select(t => Task.Run(() => c.ValidarAsync("Google", t, nonce), TestContext.Current.CancellationToken)));

        Assert.Equal(1, resultados.Count(r => r is not null));
    }

    // Token Google com o nonce dado, assinado com a chave e o algoritmo dados.
    private static string Forjar(string nonce, SecurityKey chave, string algoritmo, string emissor = EmissorOidcFalso.EmissorGoogle, string audiencia = "google-web.apps.googleusercontent.com") =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = emissor,
            Audience = audiencia,
            Claims = new Dictionary<string, object> { ["sub"] = "sub-123", ["nonce"] = nonce },
            Expires = DateTime.UtcNow.AddHours(1),
            SigningCredentials = new SigningCredentials(chave, algoritmo),
        });

    private static string Base64Url(string json) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(json));

    // Lê a chave pública que o emissor serve no JWKS: (kid, módulo).
    private static async Task<(string Kid, byte[] Modulo)> LerJwksAsync(EmissorOidcFalso emissor)
    {
        using var cliente = new HttpClient(emissor.CriarHandler());
        using var doc = JsonDocument.Parse(await cliente.GetStringAsync("https://jwks.exemplo.test/keys", TestContext.Current.CancellationToken));
        var chave = doc.RootElement.GetProperty("keys")[0];
        return (chave.GetProperty("kid").GetString()!, Base64UrlEncoder.DecodeBytes(chave.GetProperty("n").GetString()));
    }

    private static string ForjarAlgNone(string nonce, string sub)
    {
        var agora = DateTimeOffset.UtcNow;
        var corpo = Base64Url($$"""{"iss":"{{EmissorOidcFalso.EmissorFacebookLimitado}}","aud":"1234567890","sub":"{{sub}}","nonce":"{{nonce}}","nbf":{{agora.ToUnixTimeSeconds()}},"exp":{{agora.AddHours(1).ToUnixTimeSeconds()}}}""");
        return $"{Base64Url("""{"alg":"none","typ":"JWT"}""")}.{corpo}.";
    }

    [Fact]
    public async Task ValidarAsync_AlgNone_Nulo()
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var agora = DateTimeOffset.UtcNow;
        var cabecalho = Base64Url("""{"alg":"none","typ":"JWT"}""");
        var corpo = Base64Url($$"""{"iss":"{{EmissorOidcFalso.EmissorGoogle}}","aud":"google-web.apps.googleusercontent.com","sub":"sub-123","nonce":"{{nonce}}","nbf":{{agora.ToUnixTimeSeconds()}},"exp":{{agora.AddHours(1).ToUnixTimeSeconds()}}}""");

        Assert.Null(await c.ValidarAsync("Google", $"{cabecalho}.{corpo}.", nonce));
    }

    [Fact]
    public async Task ValidarAsync_Hs256ComModuloPublicoComoSegredo_Nulo()
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var (kid, modulo) = await LerJwksAsync(c.Emissor);
        var token = Forjar(nonce, new SymmetricSecurityKey(modulo) { KeyId = kid }, SecurityAlgorithms.HmacSha256);

        Assert.Null(await c.ValidarAsync("Google", token, nonce));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ValidarAsync_KidAusenteOuDesconhecidoComChaveForaDoJwks_Nulo(bool comKid)
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        using var rsa = RSA.Create(2048);
        var token = Forjar(nonce, new RsaSecurityKey(rsa) { KeyId = comKid ? "kid-desconhecido" : null }, SecurityAlgorithms.RsaSha256);

        Assert.Null(await c.ValidarAsync("Google", token, nonce));
    }

    [Fact]
    public async Task ValidarAsync_KidDoJwksComAssinaturaDeOutraChave_Nulo()
    {
        // Sem a chave privada do emissor não se assina com a chave do JWKS; usa-se o kid do JWKS com outra chave (assinatura inválida).
        using var c = new Cenario();
        var nonce = c.Nonce();
        var (kid, _) = await LerJwksAsync(c.Emissor);
        using var rsa = RSA.Create(2048);
        var token = Forjar(nonce, new RsaSecurityKey(rsa) { KeyId = kid }, SecurityAlgorithms.RsaSha256);

        Assert.Null(await c.ValidarAsync("Google", token, nonce));
    }

    [Fact]
    public async Task ValidarAsync_GoogleDesligado_Nulo()
    {
        using var c = new Cenario(ConfiguracaoSem("Identidade:Externos:Google"));
        var nonce = c.Nonce();

        Assert.Null(await c.ValidarAsync("Google", c.Token("Google", nonce), nonce));
    }

    private static string NovoIdFacebook() => Guid.NewGuid().ToString("N");

    [Fact]
    public async Task ValidarAsync_FacebookValido_DevolveIdSemEmailGarantido()
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var id = NovoIdFacebook();
        var token = c.TokenFacebook(id);

        var identidade = await c.ValidarAsync("Facebook", token, nonce);

        Assert.NotNull(identidade);
        Assert.Equal("Facebook", identidade.Fornecedor);
        Assert.Equal(id, identidade.Chave);
        Assert.Equal("ana@exemplo.test", identidade.Email);
        Assert.False(identidade.EmailGarantido);
        // O nonce gastou-se com o token aceite.
        Assert.Null(await c.ValidarAsync("Facebook", token, nonce));
    }

    [Fact]
    public async Task ValidarAsync_FacebookLimitado_DevolveSubComoFacebook()
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var sub = NovoIdFacebook();
        var email = $"ana-{Guid.NewGuid():N}@exemplo.test";
        var token = c.Token("FacebookLimitado", nonce, sub, email);

        var identidade = await c.ValidarAsync("Facebook", token, nonce);

        Assert.NotNull(identidade);
        Assert.Equal("Facebook", identidade.Fornecedor);
        Assert.Equal(sub, identidade.Chave);
        Assert.Equal(email, identidade.Email);
        Assert.False(identidade.EmailGarantido);
        // O nonce gastou-se com o token aceite.
        Assert.Null(await c.ValidarAsync("Facebook", token, nonce));
    }

    [Theory]
    [InlineData(LimitadoMau.AudienciaDeOutraApp)]
    [InlineData(LimitadoMau.EmissorDaGoogle)]
    [InlineData(LimitadoMau.Expirado)]
    [InlineData(LimitadoMau.SemNonce)]
    [InlineData(LimitadoMau.NonceDeOutroPedido)]
    [InlineData(LimitadoMau.OutraChave)]
    [InlineData(LimitadoMau.AlgNone)]
    [InlineData(LimitadoMau.Hs256ComChaveQualquer)]
    [InlineData(LimitadoMau.AssinaturaTruncada)]
    public async Task ValidarAsync_FacebookLimitadoRecusado_Nulo(LimitadoMau defeito)
    {
        using var c = new Cenario();
        using var outroEmissor = new EmissorOidcFalso();
        var nonce = c.Nonce();
        var sub = NovoIdFacebook();
        var token = defeito switch
        {
            LimitadoMau.AudienciaDeOutraApp => c.Emissor.EmitirToken(EmissorOidcFalso.EmissorFacebookLimitado, "999", sub, Claims(nonce)),
            LimitadoMau.EmissorDaGoogle => c.Emissor.EmitirToken(EmissorOidcFalso.EmissorGoogle, "1234567890", sub, Claims(nonce)),
            LimitadoMau.Expirado => HostApi.TokenOidc(c.Emissor, "FacebookLimitado", nonce, sub, null, null, DateTimeOffset.UtcNow.AddHours(-2)),
            LimitadoMau.SemNonce => c.Emissor.EmitirToken(EmissorOidcFalso.EmissorFacebookLimitado, "1234567890", sub),
            LimitadoMau.NonceDeOutroPedido => c.Token("FacebookLimitado", c.Nonce(), sub),
            LimitadoMau.AlgNone => ForjarAlgNone(nonce, sub),
            LimitadoMau.Hs256ComChaveQualquer => Forjar(nonce, new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)), SecurityAlgorithms.HmacSha256, EmissorOidcFalso.EmissorFacebookLimitado, "1234567890"),
            LimitadoMau.AssinaturaTruncada => c.Token("FacebookLimitado", nonce, sub)[..^20],
            _ => HostApi.TokenOidc(outroEmissor, "FacebookLimitado", nonce, sub),
        };

        Assert.Null(await c.ValidarAsync("Facebook", token, nonce));

        // O nonce não se gastou: um token bom com o mesmo nonce passa.
        Assert.NotNull(await c.ValidarAsync("Facebook", c.Token("FacebookLimitado", nonce, NovoIdFacebook()), nonce));
    }

    [Fact]
    public async Task ValidarAsync_FacebookSemEmail_EmailNulo()
    {
        using var c = new Cenario();
        var nonce = c.Nonce();

        var identidade = await c.ValidarAsync("Facebook", c.TokenFacebook(NovoIdFacebook(), email: null), nonce);

        Assert.NotNull(identidade);
        Assert.Null(identidade.Email);
        Assert.False(identidade.EmailGarantido);
    }

    [Theory]
    [InlineData(FacebookMau.EmitidoHa10Minutos)]
    [InlineData(FacebookMau.EmitidoDaqui6Minutos)]
    [InlineData(FacebookMau.OutraApp)]
    [InlineData(FacebookMau.SemIssuedAt)]
    [InlineData(FacebookMau.IdDiferenteNoMe)]
    [InlineData(FacebookMau.TokenDesconhecido)]
    [InlineData(FacebookMau.SegredoErradoNaConfiguracao)]
    [InlineData(FacebookMau.JsonInvalido)]
    [InlineData(FacebookMau.IdComU0000)]
    [InlineData(FacebookMau.IdCom1025Bytes)]
    public async Task ValidarAsync_FacebookRecusado_NuloSemGastarNonce(FacebookMau caso)
    {
        var configuracao = caso == FacebookMau.SegredoErradoNaConfiguracao
            ? new Dictionary<string, string?>(HostApi.ConfiguracaoFormasEntrada) { ["Identidade:Externos:Facebook:AppSecret"] = "segredo-errado" }
            : null;
        using var c = new Cenario(configuracao);
        var nonce = c.Nonce();
        var id = NovoIdFacebook();
        var mau = caso switch
        {
            FacebookMau.EmitidoHa10Minutos => c.TokenFacebook(id, ha: TimeSpan.FromMinutes(10)),
            FacebookMau.EmitidoDaqui6Minutos => c.TokenFacebook(id, ha: TimeSpan.FromMinutes(-6)),
            FacebookMau.OutraApp => c.TokenFacebook(id, appId: "999"),
            FacebookMau.SemIssuedAt => c.TokenFacebook(id, semEmitidoEm: true),
            FacebookMau.IdDiferenteNoMe => c.TokenFacebook(id, idNoMe: NovoIdFacebook()),
            FacebookMau.IdComU0000 => c.TokenFacebook(id + "\0x"),
            FacebookMau.IdCom1025Bytes => c.TokenFacebook(new string('a', 1025)),
            _ => c.TokenFacebook(id),
        };
        if (caso == FacebookMau.TokenDesconhecido)
        {
            mau = "token-que-o-graph-nunca-emitiu";
        }

        if (caso == FacebookMau.JsonInvalido)
        {
            c.Graph.Modo = ModoGraph.TextoNaoJson;
        }

        Assert.Null(await c.ValidarAsync("Facebook", mau, nonce));

        // O nonce não se gastou: um token bom com o mesmo nonce passa, se o segredo e o Graph estiverem certos.
        c.Graph.Modo = null;
        var bom = c.TokenFacebook(NovoIdFacebook());
        var depois = await c.ValidarAsync("Facebook", bom, nonce);
        if (caso == FacebookMau.SegredoErradoNaConfiguracao)
        {
            Assert.Null(depois);
        }
        else
        {
            Assert.NotNull(depois);
        }
    }

    [Fact]
    public async Task ValidarAsync_FacebookNoveMinutos_Aceita()
    {
        using var c = new Cenario();
        var nonce = c.Nonce();

        var identidade = await c.ValidarAsync("Facebook", c.TokenFacebook(NovoIdFacebook(), ha: TimeSpan.FromMinutes(9) + TimeSpan.FromSeconds(50)), nonce);

        Assert.NotNull(identidade);
    }

    [Theory]
    [InlineData(GraphFalha.Erro500)]
    [InlineData(GraphFalha.Rede)]
    [InlineData(GraphFalha.Timeout)]
    [InlineData(GraphFalha.CorpoGrande)]
    public async Task ValidarAsync_FacebookGraphIndisponivel_LancaSemGastarNonce(GraphFalha falha)
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var token = c.TokenFacebook(NovoIdFacebook());
        c.Graph.Modo = Enum.Parse<ModoGraph>(falha.ToString());

        await Assert.ThrowsAsync<FornecedorIndisponivelException>(() => c.ValidarAsync("Facebook", token, nonce));

        // O Graph volta e o mesmo nonce ainda serve.
        c.Graph.Modo = null;
        Assert.NotNull(await c.ValidarAsync("Facebook", token, nonce));
    }

    [Theory]
    [InlineData(ModoGraph.CharsetInvalidoDebugToken)]
    [InlineData(ModoGraph.CharsetInvalidoMe)]
    public async Task ValidarAsync_FacebookCharsetInvalido_NuloSemLancar(ModoGraph modo)
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var token = c.TokenFacebook(NovoIdFacebook());
        c.Graph.Modo = modo;

        Assert.Null(await c.ValidarAsync("Facebook", token, nonce));

        // O nonce não se gastou.
        c.Graph.Modo = null;
        Assert.NotNull(await c.ValidarAsync("Facebook", token, nonce));
    }

    [Fact]
    public async Task ValidarAsync_FacebookPedidoAoMe_PedeSoIdEEmail()
    {
        using var c = new Cenario();

        Assert.NotNull(await c.ValidarAsync("Facebook", c.TokenFacebook(NovoIdFacebook()), c.Nonce()));

        var me = Assert.Single(c.Graph.Pedidos, u => u.AbsolutePath.EndsWith("/me", StringComparison.Ordinal));
        Assert.Contains("fields=id,email&", me.Query + "&", StringComparison.Ordinal);
        Assert.DoesNotContain("name", me.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValidarAsync_FacebookDesligado_Nulo()
    {
        using var c = new Cenario(ConfiguracaoSem("Identidade:Externos:Facebook"));
        var nonce = c.Nonce();

        Assert.Null(await c.ValidarAsync("Facebook", c.TokenFacebook(NovoIdFacebook()), nonce));
    }

    [Theory]
    [InlineData(EmailMau.Ausente)]
    [InlineData(EmailMau.Vazio)]
    [InlineData(EmailMau.Com257Caracteres)]
    [InlineData(EmailMau.ComU0000)]
    [InlineData(EmailMau.NaoTexto)]
    public async Task ValidarAsync_EmailAusenteOuInvalido_EmailNulo(EmailMau defeito)
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var claims = new Dictionary<string, object> { ["nonce"] = nonce };
        switch (defeito)
        {
            case EmailMau.Vazio:
                claims["email"] = string.Empty;
                break;
            case EmailMau.Com257Caracteres:
                claims["email"] = new string('a', 257);
                break;
            case EmailMau.ComU0000:
                claims["email"] = "ana\0@exemplo.test";
                break;
            case EmailMau.NaoTexto:
                claims["email"] = 5;
                break;
        }

        var identidade = await c.ValidarAsync("Google", c.Token("Google", nonce, email: null, afirmacoes: claims), nonce);

        Assert.NotNull(identidade);
        Assert.Equal("sub-123", identidade.Chave);
        Assert.Null(identidade.Email);
    }

    // Regra P6: o fornecedor garante que o email é de quem entra. O Google só com email_verified e gmail.com ou hd igual ao domínio;
    // a Apple com email_verified (que manda texto); a Microsoft com xms_edov. «verificado» nulo = afirmação ausente.
    [Theory]
    [InlineData("Google", "ana@gmail.com", true, null, true)]
    [InlineData("Google", "ana@GMAIL.com", true, null, true)]
    [InlineData("Google", "ana@gmail.com", "true", null, true)]
    [InlineData("Google", "ana@gmail.com", "TRUE", null, true)]
    [InlineData("Google", "ana@empresa.test", true, null, false)]
    [InlineData("Google", "ana@empresa.test", true, "outra.test", false)]
    [InlineData("Google", "ana@empresa.test", null, "empresa.test", false)]
    [InlineData("Google", "ana@gmail.com", null, null, false)]
    [InlineData("Google", "ana@gmail.com", false, null, false)]
    [InlineData("Google", "ana@gmail.com", "false", null, false)]
    [InlineData("Google", "ana@empresa.test", true, "empresa.test", true)]
    [InlineData("Google", "ana@EMPRESA.test", true, "empresa.TEST", true)]
    [InlineData("Google", "ana@x@empresa.test", true, "empresa.test", true)]
    [InlineData("Google", "ana@sub.empresa.test", true, "empresa.test", false)]
    [InlineData("Google", "ana@empresa.test", false, "empresa.test", false)]
    [InlineData("Apple", "ana@empresa.test", true, null, true)]
    [InlineData("Apple", "ana@empresa.test", "true", null, true)]
    [InlineData("Apple", "ana@empresa.test", "false", null, false)]
    [InlineData("Apple", "ana@empresa.test", null, null, false)]
    [InlineData("Microsoft", "ana@empresa.test", true, null, true)]
    [InlineData("Microsoft", "ana@empresa.test", "true", null, true)]
    [InlineData("Microsoft", "ana@empresa.test", false, null, false)]
    [InlineData("Microsoft", "ana@empresa.test", null, null, false)]
    [InlineData("Google", null, true, "empresa.test", false)]
    [InlineData("Apple", null, true, null, false)]
    [InlineData("Microsoft", null, true, null, false)]
    public async Task ValidarAsync_RegraP6_EmailGarantido(string fornecedor, string? email, object? verificado, string? hd, bool esperado)
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var claims = Claims(nonce);
        if (verificado is not null)
        {
            claims[fornecedor == "Microsoft" ? "xms_edov" : "email_verified"] = verificado;
        }

        if (hd is not null)
        {
            claims["hd"] = hd;
        }

        var identidade = await c.ValidarAsync(fornecedor, c.Token(fornecedor, nonce, email: email, afirmacoes: claims), nonce);

        Assert.NotNull(identidade);
        Assert.Equal(email, identidade.Email);
        Assert.Equal(esperado, identidade.EmailGarantido);
    }

    [Fact]
    public async Task ValidarAsync_Email256Caracteres_Mantem()
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var email = new string('a', 256);

        var identidade = await c.ValidarAsync("Google", c.Token("Google", nonce, email: email), nonce);

        Assert.NotNull(identidade);
        Assert.Equal(email, identidade.Email);
    }

    // Nenhum registo, nem na mensagem nem na excepção, traz o que é secreto.
    private static void ConferirSemSegredos(Cenario c, params string[] proibidos) =>
        Assert.All(c.Logs.Registos, r => Assert.All(proibidos, p => Assert.DoesNotContain(p, $"{r.Mensagem} {r.Excepcao}", StringComparison.Ordinal)));

    public static TheoryData<string, ModoGraph> CasosMetadadosInacessiveis()
    {
        var casos = new TheoryData<string, ModoGraph>();
        foreach (var fornecedor in new[] { "Google", "Apple", "Microsoft", "FacebookLimitado" })
        {
            foreach (var modo in new[] { ModoGraph.Metadados500, ModoGraph.MetadadosRede, ModoGraph.MetadadosTimeout, ModoGraph.Jwks500, ModoGraph.JwksRede })
            {
                casos.Add(fornecedor, modo);
            }
        }

        return casos;
    }

    [Theory]
    [MemberData(nameof(CasosMetadadosInacessiveis))]
    public async Task ValidarAsync_MetadadosInacessiveis_LancaSemGastarNonce(string fornecedor, ModoGraph falha)
    {
        using var c = new Cenario();
        var nome = fornecedor == "FacebookLimitado" ? "Facebook" : fornecedor;
        var nonce = c.Nonce();
        var sub = Guid.NewGuid().ToString("N");
        var token = c.Token(fornecedor, nonce, sub, afirmacoes: fornecedor == "Microsoft" ? Claims(nonce, ("oid", Guid.NewGuid().ToString("D"))) : null);
        c.Graph.Modo = falha;

        var excepcao = await Assert.ThrowsAsync<FornecedorIndisponivelException>(() => c.ValidarAsync(nome, token, nonce));

        Assert.Null(excepcao.InnerException);
        var aviso = Assert.Single(c.Avisos);
        Assert.Contains(nome, aviso, StringComparison.Ordinal);
        Assert.Contains(falha == ModoGraph.MetadadosTimeout ? nameof(TaskCanceledException) : nameof(HttpRequestException), aviso, StringComparison.Ordinal);
        ConferirSemSegredos(c, token, nonce, sub, "https://");

        // Sem a falha, o mesmo nonce passa.
        c.Graph.Modo = null;
        Assert.NotNull(await c.ValidarAsync(nome, token, nonce));
    }

    [Theory]
    [InlineData("Google", "lixo", false)]
    [InlineData("Google", "a.b.c", false)]
    [InlineData("Facebook", "a.b.c", false)]
    [InlineData("Google", null, true)]
    public async Task ValidarAsync_LixoComMetadadosInacessiveis_NuloSemDescarregar(string fornecedor, string? lixo, bool nonceInvalido)
    {
        using var c = new Cenario();
        c.Graph.Modo = ModoGraph.MetadadosRede;
        var nonce = nonceInvalido ? "nonce-invalido" : c.Nonce();

        Assert.Null(await c.ValidarAsync(fornecedor, lixo ?? c.Token(fornecedor, nonce), nonce));

        Assert.Equal(0, c.Graph.PedidosMetadados);
        Assert.Empty(c.Avisos);
    }

    [Fact]
    public async Task ValidarAsync_PedidoCanceladoNaDescarga_PropagaCancelamento()
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var token = c.Token("Google", nonce);
        c.Graph.Modo = ModoGraph.MetadadosPresos;
        using var cancelamento = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var validacao = c.ValidarAsync("Google", token, nonce, cancelamento.Token);
        await c.Graph.Preso.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        await cancelamento.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => validacao);
        Assert.Empty(c.Avisos);
    }

    [Fact]
    public async Task ValidarAsync_RenovacaoFalhadaComCache_ContinuaAValidar()
    {
        using var c = new Cenario();
        var primeiro = c.Nonce();
        Assert.NotNull(await c.ValidarAsync("Google", c.Token("Google", primeiro), primeiro));
        var descargas = c.Graph.PedidosMetadados;
        c.Graph.Modo = ModoGraph.MetadadosRede;
        var segundo = c.Nonce();
        using var rsa = RSA.Create(2048);

        Assert.Null(await c.ValidarAsync("Google", Forjar(segundo, new RsaSecurityKey(rsa) { KeyId = "kid-desconhecido" }, SecurityAlgorithms.RsaSha256), segundo));

        // A renovação corre em fundo: espera-se por ela antes de validar o token seguinte.
        for (var i = 0; i < 100 && c.Graph.PedidosMetadados == descargas; i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Assert.True(c.Graph.PedidosMetadados > descargas);
        var terceiro = c.Nonce();
        Assert.NotNull(await c.ValidarAsync("Google", c.Token("Google", terceiro), terceiro));
    }

    // Estado 0: sem resposta; o «corpo» diz o modo e o «codigo» é o tipo do erro esperado no aviso.
    [Theory]
    [InlineData(400, """{"error":{"message":"segredo-do-graph","code":1}}""", "1")]
    [InlineData(400, """{"error":{"message":"segredo-do-graph","code":2}}""", "2")]
    [InlineData(400, """{"error":{"message":"segredo-do-graph","code":4}}""", "4")]
    [InlineData(400, """{"error":{"message":"segredo-do-graph","code":17}}""", "17")]
    [InlineData(400, """{"error":{"message":"segredo-do-graph","code":32}}""", "32")]
    [InlineData(400, """{"error":{"message":"segredo-do-graph","code":613}}""", "613")]
    [InlineData(400, """{"error":{"message":"segredo-do-graph","code":190,"is_transient":true}}""", "190")]
    [InlineData(429, "", null)]
    [InlineData(407, "", null)]
    [InlineData(403, "<html>segredo-do-graph</html>", null)]
    [InlineData(400, "{}", null)]
    [InlineData(500, "", null)]
    [InlineData(0, nameof(ModoGraph.Rede), nameof(HttpRequestException))]
    [InlineData(0, nameof(ModoGraph.Timeout), nameof(TaskCanceledException))]
    public async Task ValidarAsync_FacebookErroPassageiroDoGraph_LancaSemGastarNonce(int estado, string corpo, string? codigo)
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var token = c.TokenFacebook(NovoIdFacebook());
        if (estado == 0)
        {
            c.Graph.Modo = Enum.Parse<ModoGraph>(corpo);
        }
        else
        {
            c.Graph.RespostaGraph = (estado, corpo, corpo.StartsWith('<') ? "text/html" : "application/json");
        }

        await Assert.ThrowsAsync<FornecedorIndisponivelException>(() => c.ValidarAsync("Facebook", token, nonce));

        var aviso = Assert.Single(c.Avisos);
        if (estado != 0)
        {
            Assert.Matches($@"\b{estado}\b", aviso);
        }

        if (codigo is not null)
        {
            Assert.Matches($@"\b{codigo}\b", aviso);
        }

        ConferirSemSegredos(c, "segredo-do-graph", token, HostApi.SegredoFacebookDeTeste, "graph.facebook.com");

        // O Graph volta e o mesmo nonce ainda serve.
        c.Graph.Modo = null;
        c.Graph.RespostaGraph = null;
        Assert.NotNull(await c.ValidarAsync("Facebook", token, nonce));
    }

    [Theory]
    [InlineData(400, 190, "application/json")]
    [InlineData(400, 100, "application/json")]
    [InlineData(401, 190, "application/json")]
    [InlineData(400, 190, "text/javascript")]
    public async Task ValidarAsync_FacebookErroDoGraph_NuloComAviso(int estado, int codigo, string tipo)
    {
        using var c = new Cenario();
        var nonce = c.Nonce();
        var token = c.TokenFacebook(NovoIdFacebook());
        c.Graph.RespostaGraph = (estado, $$$"""{"error":{"message":"segredo-do-graph","code":{{{codigo}}}}}""", tipo);

        Assert.Null(await c.ValidarAsync("Facebook", token, nonce));

        var aviso = Assert.Single(c.Avisos);
        Assert.Matches($@"\b{estado}\b", aviso);
        Assert.Matches($@"\b{codigo}\b", aviso);
        ConferirSemSegredos(c, "segredo-do-graph", token, HostApi.SegredoFacebookDeTeste, "graph.facebook.com");
    }

    [Theory]
    [InlineData("Microsoft", true)]
    [InlineData("Google", true)]
    [InlineData("Apple", true)]
    [InlineData("Facebook", true)]
    [InlineData("google", false)]
    [InlineData("GOOGLE", false)]
    [InlineData(" Google", false)]
    [InlineData("ChaveAcesso", false)]
    [InlineData("1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TentarFornecedor_Nomes_SoOsQuatroOrdinais(string? nome, bool esperado)
    {
        var encontrado = ValidadorTokensExternos.TentarFornecedor(nome, out var forma);

        Assert.Equal(esperado, encontrado);
        if (esperado)
        {
            Assert.Equal(nome, forma.ToString());
        }
    }
}
