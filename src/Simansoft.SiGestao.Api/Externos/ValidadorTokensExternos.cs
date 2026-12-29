using System.Buffers.Text;
using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

using Simansoft.SiGestao.Api.Seguranca;

namespace Simansoft.SiGestao.Api.Externos;

/// <summary>Identidade validada de um fornecedor externo; o fornecedor é um dos nomes de <see cref="FormaEntrada"/>. <c>EmailGarantido</c>: o fornecedor garante que o email é do titular (regra P6).</summary>
internal sealed record IdentidadeExterna(string Fornecedor, string Chave, string? Email, bool EmailGarantido);

/// <summary>Emite nonces de uso único e valida ID tokens OIDC da Microsoft, da Google, da Apple e do Facebook (Limited Login, que é um JWT) e tokens de acesso clássicos do Facebook, pelo Graph (secção 7 da especificação). Devolve nulo, sem lançar, em qualquer falha, excepto <see cref="FornecedorIndisponivelException"/> quando é o fornecedor que falha (metadados, JWKS ou Graph). No log só entram essa falha e as recusas do Graph, sem tokens, nonces nem URI.</summary>
internal sealed partial class ValidadorTokensExternos
{
    /// <summary>Nome do cliente HTTP que descarrega os metadados e as chaves dos fornecedores.</summary>
    internal const string NomeCliente = "Simansoft.SiGestao.Externos";

    /// <summary>Propósito do nonce; sem sub-propósito, porque ainda não há utilizador.</summary>
    internal const string PropositoNonce = "Simansoft.SiGestao.NonceExterno";

    private const int MaximoChaveBytes = 1024;
    private const int MaximoEmail = 256;
    private const string PrefixoMicrosoft = "https://login.microsoftonline.com/";

    private readonly Dictionary<FormaEntrada, TokenValidationParameters> _fornecedores = [];
    private readonly TokenValidationParameters? _limitado;
    private readonly ITimeLimitedDataProtector _protector;
    private readonly RegistoUsoUnico _usados;
    private readonly IHttpClientFactory _clientes;
    private readonly OpcoesFacebook? _facebook;
    private readonly TimeProvider _relogio;
    private readonly ILogger<ValidadorTokensExternos> _log;

    public ValidadorTokensExternos(OpcoesIdentidade opcoes, IHttpClientFactory clientes, IDataProtectionProvider protecao, RegistoUsoUnico usados, TimeProvider relogio, ILogger<ValidadorTokensExternos> log)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        _clientes = clientes;
        _facebook = opcoes.Facebook;
        _relogio = relogio;
        _log = log;
        _protector = protecao.CreateProtector(PropositoNonce).ToTimeLimitedDataProtector();
        _usados = usados;
        var descarregador = new Descarregador(clientes);

        if (opcoes.Google is { } google)
        {
            Registar(FormaEntrada.Google, "https://accounts.google.com", google.ClientIds, ["https://accounts.google.com", "accounts.google.com"], null);
        }

        if (opcoes.Apple is { } apple)
        {
            Registar(FormaEntrada.Apple, "https://appleid.apple.com", apple.ClientIds, ["https://appleid.apple.com"], null);
        }

        if (opcoes.Microsoft is { } microsoft)
        {
            Registar(FormaEntrada.Microsoft, PrefixoMicrosoft + "common/v2.0", [microsoft.ClientId], null, (iss, token, _) => ValidarEmissorMicrosoft(iss, token, microsoft.Inquilinos));
        }

        if (opcoes.Facebook is { } facebook)
        {
            // Limited Login (iOS): ID token OIDC; a Meta publica os metadados com a barra final.
            _limitado = Parametros("https://limited.facebook.com/.well-known/openid-configuration/", [facebook.AppId], ["https://www.facebook.com"], null);
        }

        void Registar(FormaEntrada forma, string raiz, IReadOnlyList<string> audiencias, string[]? emissores, IssuerValidator? validador) =>
            _fornecedores[forma] = Parametros(raiz + "/.well-known/openid-configuration", audiencias, emissores, validador);

        TokenValidationParameters Parametros(string metadados, IReadOnlyList<string> audiencias, string[]? emissores, IssuerValidator? validador) => new()
        {
            ConfigurationManager = new ConfigurationManager<OpenIdConnectConfiguration>(metadados, new OpenIdConnectConfigurationRetriever(), descarregador),
            ValidAudiences = audiencias,
            ValidAlgorithms = ["RS256"],
            ValidIssuers = emissores,
            IssuerValidator = validador,
        };
    }

    /// <summary>Emite um nonce: 32 bytes aleatórios, protegidos, válidos 10 minutos.</summary>
    /// <param name="protecao">Fornecedor de protecção de dados.</param>
    /// <returns>O nonce.</returns>
    public static string EmitirNonce(IDataProtectionProvider protecao) =>
        protecao.CreateProtector(PropositoNonce).ToTimeLimitedDataProtector()
            .Protect(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32)), TimeSpan.FromMinutes(10));

    /// <summary>Converte o nome de um fornecedor externo; só os quatro nomes exactos.</summary>
    /// <param name="nome">Nome vindo do pedido.</param>
    /// <param name="forma">A forma de entrar do fornecedor.</param>
    /// <returns>Verdadeiro se o nome é de um fornecedor.</returns>
    public static bool TentarFornecedor(string? nome, out FormaEntrada forma)
    {
        switch (nome)
        {
            case "Microsoft":
                forma = FormaEntrada.Microsoft;
                return true;
            case "Google":
                forma = FormaEntrada.Google;
                return true;
            case "Apple":
                forma = FormaEntrada.Apple;
                return true;
            case "Facebook":
                forma = FormaEntrada.Facebook;
                return true;
            default:
                forma = default;
                return false;
        }
    }

    /// <summary>Valida o ID token e o nonce; o nonce só se gasta com um token válido.</summary>
    /// <param name="fornecedor">Fornecedor do token.</param>
    /// <param name="token">ID token, ou token de acesso clássico do Facebook (qualquer texto que não seja um JWT).</param>
    /// <param name="nonce">Nonce emitido por <see cref="EmitirNonce"/>.</param>
    /// <param name="ct">Cancelamento.</param>
    /// <returns>A identidade, ou nulo se o fornecedor estiver desligado ou algo falhar.</returns>
    /// <exception cref="FornecedorIndisponivelException">O fornecedor não respondeu: metadados ou JWKS sem configuração em cache, ou o Graph do Facebook com um erro passageiro.</exception>
    public async Task<IdentidadeExterna?> ValidarAsync(FormaEntrada fornecedor, string token, string nonce, CancellationToken ct)
    {
        TokenValidationParameters? parametros = null;
        if (fornecedor == FormaEntrada.Facebook ? _facebook is null : !_fornecedores.TryGetValue(fornecedor, out parametros))
        {
            return null;
        }

        string valor;
        DateTimeOffset validoAte;
        try
        {
            valor = _protector.Unprotect(nonce, out validoAte);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            return null;
        }

        var manipulador = new JsonWebTokenHandler();
        if (fornecedor == FormaEntrada.Facebook && manipulador.CanReadToken(token))
        {
            // JWT compacto: Limited Login, pelo caminho OIDC.
            parametros = _limitado;
        }
        else if (fornecedor == FormaEntrada.Facebook)
        {
            // Token opaco, sem afirmação nonce: o nonce só se gasta com o token aceite.
            if (await ValidarFacebookAsync(_facebook!, token, ct) is not { } perfil || !_usados.TentarUsar(RegistoUsoUnico.PrefixoNonceExterno, valor, validoAte))
            {
                return null;
            }

            return new IdentidadeExterna(fornecedor.ToString(), perfil.Chave, EmailValido(perfil.Email), false);
        }

        // Um token ilegível sai já, sem descarregar nada: o CanReadToken aceita «a.b.c».
        try
        {
            _ = manipulador.ReadJsonWebToken(token);
        }
        catch (Exception e) when (e is ArgumentException or SecurityTokenException)
        {
            return null;
        }

        // Os metadados e o JWKS à parte, para distinguir a falha do fornecedor da do token. A descarga é partilhada e não segue o ct.
        try
        {
            await parametros!.ConfigurationManager.GetBaseConfigurationAsync(ct).WaitAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Sem a excepção original: a mensagem traz o URI.
            AvisarSemResposta(fornecedor, (e.InnerException ?? e).GetType().Name);
            throw new FornecedorIndisponivelException();
        }

        TokenValidationResult resultado;
        try
        {
            resultado = await manipulador.ValidateTokenAsync(token, parametros).WaitAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return null;
        }

        if (!resultado.IsValid
            || Texto(resultado, "nonce") is not { } afirmado
            || !(afirmado == nonce || string.Equals(afirmado, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(nonce))), StringComparison.OrdinalIgnoreCase))
            || Chave(fornecedor, resultado) is not { } chave
            || !_usados.TentarUsar(RegistoUsoUnico.PrefixoNonceExterno, valor, validoAte))
        {
            return null;
        }

        var email = EmailValido(Texto(resultado, "email"));
        return new IdentidadeExterna(fornecedor.ToString(), chave, email, email is not null && EmailGarantido(fornecedor, resultado, email));
    }

    private static string? EmailValido(string? email) =>
        email is { Length: >= 1 and <= MaximoEmail } && !email.Contains('\0', StringComparison.Ordinal) ? email : null;

    // debug_token e /me: nulo se o Graph recusa; FornecedorIndisponivelException se não responde ou o erro é passageiro.
    private async Task<(string Chave, string? Email)?> ValidarFacebookAsync(OpcoesFacebook opcoes, string token, CancellationToken ct)
    {
        var raiz = $"https://graph.facebook.com/{opcoes.VersaoGraph}/";
        var debug = await GraphAsync(
            raiz + $"debug_token?input_token={Uri.EscapeDataString(token)}&access_token={Uri.EscapeDataString(opcoes.AppId + "|" + opcoes.AppSecret)}",
            ApiJsonContext.Default.RespostaDebugTokenFacebook,
            ct);
        var agora = _relogio.GetUtcNow().ToUnixTimeSeconds();
        if (debug?.Data is not { IsValid: true, UserId: { Length: > 0 } userId, IssuedAt: { } emitido } dados
            || !string.Equals(dados.AppId, opcoes.AppId, StringComparison.Ordinal)
            || agora - emitido >= 600
            || emitido > agora + 300)
        {
            return null;
        }

        var prova = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(opcoes.AppSecret), Encoding.UTF8.GetBytes(token)));
        var perfil = await GraphAsync(
            raiz + $"me?fields=id,email&access_token={Uri.EscapeDataString(token)}&appsecret_proof={prova}",
            ApiJsonContext.Default.PerfilFacebook,
            ct);
        return perfil?.Id is { } id && string.Equals(id, userId, StringComparison.Ordinal) && ChaveValida(id) ? (id, perfil.Email) : null;
    }

    private async Task<T?> GraphAsync<T>(string url, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> tipo, CancellationToken ct)
        where T : class
    {
        try
        {
            using var cliente = _clientes.CreateClient(NomeCliente);
            using var resposta = await cliente.GetAsync(url, ct);
            var estado = (int)resposta.StatusCode;
            if (resposta.IsSuccessStatusCode)
            {
                return await LerAsync(resposta.Content, tipo, ct);
            }

            // Num 5xx, 407 ou 429 o corpo nem se lê; nas outras, só o código e o is_transient.
            var erro = estado >= 500 || estado is 407 or 429
                ? null
                : (await LerAsync(resposta.Content, ApiJsonContext.Default.RespostaErroFacebook, ct))?.Error;
            AvisarGraph(estado, erro?.Code);
            if (erro is not { Code: { } codigo, IsTransient: false } || codigo is 1 or 2 or 4 or 17 or 32 or 613)
            {
                throw new FornecedorIndisponivelException();
            }

            return null;
        }
        catch (Exception e) when (e is HttpRequestException or IOException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            // Sem a excepção original: a mensagem pode trazer o URI com os tokens.
            AvisarSemResposta(FormaEntrada.Facebook, e.GetType().Name);
            throw new FornecedorIndisponivelException();
        }
    }

    // Corpo mal formado ou charset inválido dão nulo.
    private static async Task<T?> LerAsync<T>(HttpContent conteudo, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> tipo, CancellationToken ct)
        where T : class
    {
        try
        {
            return await conteudo.ReadFromJsonAsync(tipo, ct);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "O fornecedor {Fornecedor} não respondeu ({Erro}).")]
    private partial void AvisarSemResposta(FormaEntrada fornecedor, string erro);

    [LoggerMessage(Level = LogLevel.Warning, Message = "O Graph do Facebook respondeu com o estado {Estado} e o código {Codigo}.")]
    private partial void AvisarGraph(int estado, int? codigo);

    // Regra P6: Google só com email_verified e domínio gmail.com ou igual ao hd; Apple com email_verified; Microsoft com xms_edov.
    private static bool EmailGarantido(FormaEntrada fornecedor, TokenValidationResult resultado, string email) => fornecedor switch
    {
        FormaEntrada.Google => Verdadeiro(resultado, "email_verified")
            && email[(email.LastIndexOf('@') + 1)..] is var dominio
            && (string.Equals(dominio, "gmail.com", StringComparison.OrdinalIgnoreCase)
                || (Texto(resultado, "hd") is { Length: > 0 } hd && string.Equals(dominio, hd, StringComparison.OrdinalIgnoreCase))),
        FormaEntrada.Apple => Verdadeiro(resultado, "email_verified"),
        FormaEntrada.Microsoft => Verdadeiro(resultado, "xms_edov"),
        _ => false,
    };

    // A Apple manda o booleano como texto.
    private static bool Verdadeiro(TokenValidationResult resultado, string afirmacao) =>
        resultado.Claims.TryGetValue(afirmacao, out var valor)
        && (valor is true || (valor is string texto && string.Equals(texto, "true", StringComparison.OrdinalIgnoreCase)));

    private static string? Texto(TokenValidationResult resultado, string afirmacao) =>
        resultado.Claims.TryGetValue(afirmacao, out var valor) ? valor as string : null;

    private static string? Chave(FormaEntrada fornecedor, TokenValidationResult resultado)
    {
        string? chave;
        if (fornecedor == FormaEntrada.Microsoft)
        {
            chave = Guid.TryParseExact(Texto(resultado, "tid"), "D", out var tid) && Guid.TryParseExact(Texto(resultado, "oid"), "D", out var oid)
                ? string.Create(CultureInfo.InvariantCulture, $"{tid:D}:{oid:D}")
                : null;
        }
        else
        {
            chave = Texto(resultado, "sub");
        }

        return chave is not null && ChaveValida(chave) ? chave : null;
    }

    private static bool ChaveValida(string chave) =>
        chave.Length > 0 && !chave.Contains('\0', StringComparison.Ordinal) && Encoding.UTF8.GetByteCount(chave) <= MaximoChaveBytes;

    // O emissor da Microsoft leva o tid do próprio token; sem lista, qualquer inquilino.
    private static string ValidarEmissorMicrosoft(string emissor, SecurityToken token, IReadOnlyList<Guid> inquilinos) =>
        token is JsonWebToken jwt
        && jwt.TryGetPayloadValue("tid", out string? texto)
        && Guid.TryParseExact(texto, "D", out var tid)
        && string.Equals(emissor, $"{PrefixoMicrosoft}{tid:D}/v2.0", StringComparison.Ordinal)
        && (inquilinos.Count == 0 || inquilinos.Contains(tid))
            ? emissor
            : throw new SecurityTokenInvalidIssuerException("Emissor não aceite.") { InvalidIssuer = emissor };

    // Pede um cliente à fábrica a cada documento, para respeitar a rotação dos handlers.
    private sealed class Descarregador(IHttpClientFactory clientes) : IDocumentRetriever
    {
        public async Task<string> GetDocumentAsync(string address, CancellationToken cancel)
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                throw new ArgumentException("O endereço tem de ser https.", nameof(address));
            }

            using var cliente = clientes.CreateClient(NomeCliente);
            return await cliente.GetStringAsync(uri, cancel);
        }
    }
}
