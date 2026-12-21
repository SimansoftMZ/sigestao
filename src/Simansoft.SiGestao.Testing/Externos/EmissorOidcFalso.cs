using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;

using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Simansoft.SiGestao.Testing.Externos;

/// <summary>
/// Emissor OIDC falso: emite ID tokens RS256 e serve, por um <see cref="HttpMessageHandler"/>, os metadados, o JWKS
/// e o Graph do Facebook (<c>debug_token</c> e <c>/me</c>), para testar a validação sem chamar fornecedores reais.
/// </summary>
/// <param name="relogio">Relógio; por omissão, o do sistema.</param>
public sealed class EmissorOidcFalso(TimeProvider? relogio = null) : IDisposable
{
    /// <summary>Emissor da Google.</summary>
    public const string EmissorGoogle = "https://accounts.google.com";

    /// <summary>Emissor da Apple.</summary>
    public const string EmissorApple = "https://appleid.apple.com";

    /// <summary>Emissor do Facebook Limited Login.</summary>
    public const string EmissorFacebookLimitado = "https://www.facebook.com";

    private const string UrlJwks = "https://jwks.exemplo.test/keys";

    private readonly TimeProvider _relogio = relogio ?? TimeProvider.System;
    private readonly RSA _rsa = RSA.Create(2048);
    private readonly string _kid = Guid.NewGuid().ToString("N");
    private readonly ConcurrentDictionary<string, TokenFacebook> _tokensFacebook = new();
    private readonly Lock _assinatura = new();

    /// <summary>Identificador fixo da app do Facebook.</summary>
    public string AppIdFacebook { get; init; } = "1234567890";

    /// <summary>Segredo da app do Facebook, aleatório por instância.</summary>
    public string SegredoFacebook { get; init; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    /// <summary>Emissor da Microsoft para um inquilino.</summary>
    /// <param name="inquilino">Identificador do inquilino.</param>
    /// <returns>O emissor <c>https://login.microsoftonline.com/{inquilino}/v2.0</c>.</returns>
    public static string EmissorMicrosoft(Guid inquilino) => $"https://login.microsoftonline.com/{inquilino}/v2.0";

    /// <summary>Emite um ID token RS256.</summary>
    /// <param name="emissor">Valor de <c>iss</c>.</param>
    /// <param name="audiencia">Valor de <c>aud</c>.</param>
    /// <param name="sujeito">Valor de <c>sub</c>.</param>
    /// <param name="afirmacoes">Afirmações adicionais (por exemplo <c>nonce</c>, <c>tid</c>, <c>oid</c>).</param>
    /// <param name="emitidoEm">Instante de <c>iat</c> e <c>nbf</c>; por omissão, o relógio. O <c>exp</c> é uma hora depois.</param>
    /// <returns>O JWT compacto.</returns>
    public string EmitirToken(string emissor, string audiencia, string sujeito, IReadOnlyDictionary<string, object>? afirmacoes = null, DateTimeOffset? emitidoEm = null)
    {
        var emitido = (emitidoEm ?? _relogio.GetUtcNow()).UtcDateTime;
        var claims = new Dictionary<string, object> { ["sub"] = sujeito };
        if (afirmacoes is not null)
        {
            foreach (var (chave, valor) in afirmacoes)
            {
                claims[chave] = valor;
            }
        }

        var descritor = new SecurityTokenDescriptor
        {
            Issuer = emissor,
            Audience = audiencia,
            Claims = claims,
            IssuedAt = emitido,
            NotBefore = emitido,
            Expires = emitido.AddHours(1),
            SigningCredentials = new SigningCredentials(new RsaSecurityKey(_rsa) { KeyId = _kid }, SecurityAlgorithms.RsaSha256),
        };

        // ponytail: um lock por emissor basta para testes; a assinatura RSA partilha a chave.
        lock (_assinatura)
        {
            return new JsonWebTokenHandler().CreateToken(descritor);
        }
    }

    /// <summary>Emite um token opaco do Facebook, guardado para o Graph falso.</summary>
    /// <param name="id">Identificador do utilizador.</param>
    /// <param name="nome">Nome devolvido pelo <c>/me</c>.</param>
    /// <param name="email">Email devolvido pelo <c>/me</c>.</param>
    /// <param name="appId">App do token; nulo é o <see cref="AppIdFacebook"/>.</param>
    /// <param name="emitidoEm">Instante de emissão; por omissão, o relógio.</param>
    /// <param name="semEmitidoEm">Se verdadeiro, o <c>debug_token</c> não devolve <c>issued_at</c>.</param>
    /// <param name="idNoMe">Se indicado, o <c>/me</c> devolve este <c>id</c> em vez de <paramref name="id"/>.</param>
    /// <returns>O token.</returns>
    public string EmitirTokenFacebook(string id, string? nome = null, string? email = null, string? appId = null, DateTimeOffset? emitidoEm = null, bool semEmitidoEm = false, string? idNoMe = null)
    {
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        _tokensFacebook[token] = new TokenFacebook(id, nome, email, appId ?? AppIdFacebook, emitidoEm ?? _relogio.GetUtcNow(), semEmitidoEm, idNoMe ?? id);
        return token;
    }

    /// <summary>Cria um handler novo, ligado ao estado deste emissor.</summary>
    /// <returns>O handler.</returns>
    public HttpMessageHandler CriarHandler() => new Handler(this);

    /// <inheritdoc />
    public void Dispose() => _rsa.Dispose();

    private sealed record TokenFacebook(string Id, string? Nome, string? Email, string AppId, DateTimeOffset EmitidoEm, bool SemEmitidoEm, string IdNoMe);

    private static string Escrever(Action<Utf8JsonWriter> escrita)
    {
        using var fluxo = new MemoryStream();
        using (var w = new Utf8JsonWriter(fluxo))
        {
            escrita(w);
        }

        return Encoding.UTF8.GetString(fluxo.ToArray());
    }

    private static bool Iguais(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    private static HttpResponseMessage Json(HttpStatusCode estado, string corpo) =>
        new(estado) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Erro(string mensagem) =>
        Json(HttpStatusCode.BadRequest, Escrever(w =>
        {
            w.WriteStartObject();
            w.WriteStartObject("error");
            w.WriteString("message", mensagem);
            w.WriteNumber("code", 100);
            w.WriteEndObject();
            w.WriteEndObject();
        }));

    private static string Metadados(string emissor) =>
        Escrever(w =>
        {
            w.WriteStartObject();
            w.WriteString("issuer", emissor);
            w.WriteString("jwks_uri", UrlJwks);
            w.WriteStartArray("id_token_signing_alg_values_supported");
            w.WriteStringValue("RS256");
            w.WriteEndArray();
            w.WriteEndObject();
        });

    private string Jwks()
    {
        var p = _rsa.ExportParameters(false);
        return Escrever(w =>
        {
            w.WriteStartObject();
            w.WriteStartArray("keys");
            w.WriteStartObject();
            w.WriteString("kty", "RSA");
            w.WriteString("use", "sig");
            w.WriteString("kid", _kid);
            w.WriteString("alg", "RS256");
            w.WriteString("n", Base64UrlEncoder.Encode(p.Modulus));
            w.WriteString("e", Base64UrlEncoder.Encode(p.Exponent));
            w.WriteEndObject();
            w.WriteEndArray();
            w.WriteEndObject();
        });
    }

    private HttpResponseMessage DebugToken(System.Collections.Specialized.NameValueCollection query)
    {
        if (!Iguais(query["access_token"] ?? string.Empty, $"{AppIdFacebook}|{SegredoFacebook}"))
        {
            return Erro("Invalid OAuth access token.");
        }

        var encontrado = _tokensFacebook.TryGetValue(query["input_token"] ?? string.Empty, out var t);
        return Json(HttpStatusCode.OK, Escrever(w =>
        {
            w.WriteStartObject();
            w.WriteStartObject("data");
            if (encontrado)
            {
                w.WriteString("app_id", t!.AppId);
                w.WriteBoolean("is_valid", true);
                w.WriteString("user_id", t.Id);
                if (!t.SemEmitidoEm)
                {
                    w.WriteNumber("issued_at", t.EmitidoEm.ToUnixTimeSeconds());
                }

                w.WriteNumber("expires_at", t.EmitidoEm.AddHours(1).ToUnixTimeSeconds());
            }
            else
            {
                w.WriteBoolean("is_valid", false);
            }

            w.WriteEndObject();
            w.WriteEndObject();
        }));
    }

    private HttpResponseMessage Me(System.Collections.Specialized.NameValueCollection query)
    {
        var token = query["access_token"] ?? string.Empty;
        var prova = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(SegredoFacebook), Encoding.UTF8.GetBytes(token)));
        if (!_tokensFacebook.TryGetValue(token, out var t) || !Iguais(query["appsecret_proof"] ?? string.Empty, prova))
        {
            return Erro("Invalid appsecret_proof provided in the API argument.");
        }

        return Json(HttpStatusCode.OK, Escrever(w =>
        {
            w.WriteStartObject();
            w.WriteString("id", t.IdNoMe);
            if (t.Nome is not null)
            {
                w.WriteString("name", t.Nome);
            }

            if (t.Email is not null)
            {
                w.WriteString("email", t.Email);
            }

            w.WriteEndObject();
        }));
    }

    private sealed class Handler(EmissorOidcFalso emissor) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(Responder(request.RequestUri));

        private HttpResponseMessage Responder(Uri? uri)
        {
            if (uri is null)
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            var caminho = uri.GetLeftPart(UriPartial.Path);
            switch (caminho)
            {
                case "https://accounts.google.com/.well-known/openid-configuration":
                    return Json(HttpStatusCode.OK, Metadados(EmissorGoogle));
                case "https://appleid.apple.com/.well-known/openid-configuration":
                    return Json(HttpStatusCode.OK, Metadados(EmissorApple));
                case "https://login.microsoftonline.com/common/v2.0/.well-known/openid-configuration":
                    return Json(HttpStatusCode.OK, Metadados("https://login.microsoftonline.com/{tenantid}/v2.0"));
                case "https://limited.facebook.com/.well-known/openid-configuration":
                case "https://limited.facebook.com/.well-known/openid-configuration/":
                    return Json(HttpStatusCode.OK, Metadados(EmissorFacebookLimitado));
                case UrlJwks:
                    return Json(HttpStatusCode.OK, emissor.Jwks());
            }

            if (uri.Host == "graph.facebook.com")
            {
                var query = HttpUtility.ParseQueryString(uri.Query);
                var ultimo = uri.AbsolutePath[(uri.AbsolutePath.LastIndexOf('/') + 1)..];
                if (ultimo == "debug_token")
                {
                    return emissor.DebugToken(query);
                }

                if (ultimo == "me")
                {
                    return emissor.Me(query);
                }
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }
}
