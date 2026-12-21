using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

using Simansoft.SiGestao.Api.Seguranca;

namespace Simansoft.SiGestao.Api.Externos;

/// <summary>Identidade validada de um fornecedor externo; o fornecedor é um dos nomes de <see cref="FormaEntrada"/>. <c>EmailGarantido</c>: o fornecedor garante que o email é do titular (regra P6).</summary>
internal sealed record IdentidadeExterna(string Fornecedor, string Chave, string? Email, bool EmailGarantido);

/// <summary>Emite nonces de uso único e valida ID tokens OIDC da Microsoft, da Google e da Apple (secção 7 da especificação). Devolve nulo, sem lançar nem registar, em qualquer falha.</summary>
internal sealed class ValidadorTokensExternos
{
    /// <summary>Nome do cliente HTTP que descarrega os metadados e as chaves dos fornecedores.</summary>
    internal const string NomeCliente = "Simansoft.SiGestao.Externos";

    /// <summary>Propósito do nonce; sem sub-propósito, porque ainda não há utilizador.</summary>
    internal const string PropositoNonce = "Simansoft.SiGestao.NonceExterno";

    private const int MaximoChaveBytes = 1024;
    private const int MaximoEmail = 256;
    private const string PrefixoMicrosoft = "https://login.microsoftonline.com/";

    private readonly Dictionary<FormaEntrada, TokenValidationParameters> _fornecedores = [];
    private readonly ITimeLimitedDataProtector _protector;
    private readonly RegistoUsoUnico _usados;

    public ValidadorTokensExternos(OpcoesIdentidade opcoes, IHttpClientFactory clientes, IDataProtectionProvider protecao, RegistoUsoUnico usados)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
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

        void Registar(FormaEntrada forma, string raiz, IReadOnlyList<string> audiencias, string[]? emissores, IssuerValidator? validador)
        {
            var gestor = new ConfigurationManager<OpenIdConnectConfiguration>(raiz + "/.well-known/openid-configuration", new OpenIdConnectConfigurationRetriever(), descarregador);
            _fornecedores[forma] = new TokenValidationParameters
            {
                ConfigurationManager = gestor,
                ValidAudiences = audiencias,
                ValidAlgorithms = ["RS256"],
                ValidIssuers = emissores,
                IssuerValidator = validador,
            };
        }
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
    /// <param name="token">ID token.</param>
    /// <param name="nonce">Nonce emitido por <see cref="EmitirNonce"/>.</param>
    /// <param name="ct">Cancelamento.</param>
    /// <returns>A identidade, ou nulo se o fornecedor estiver desligado ou algo falhar.</returns>
    public async Task<IdentidadeExterna?> ValidarAsync(FormaEntrada fornecedor, string token, string nonce, CancellationToken ct)
    {
        if (!_fornecedores.TryGetValue(fornecedor, out var parametros))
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

        TokenValidationResult resultado;
        try
        {
            resultado = await new JsonWebTokenHandler().ValidateTokenAsync(token, parametros).WaitAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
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

        var email = Texto(resultado, "email");
        email = email is { Length: >= 1 and <= MaximoEmail } && !email.Contains('\0', StringComparison.Ordinal) ? email : null;
        return new IdentidadeExterna(fornecedor.ToString(), chave, email, email is not null && EmailGarantido(fornecedor, resultado, email));
    }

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

        return chave is { Length: > 0 } && !chave.Contains('\0', StringComparison.Ordinal) && Encoding.UTF8.GetByteCount(chave) <= MaximoChaveBytes ? chave : null;
    }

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
