using System.Security.Claims;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Simansoft.SiGestao.Api.Tests;

/// <summary>Esquema de autenticação de prova: autentica qualquer pedido com o cabeçalho <c>X-Teste-Esquema</c>.</summary>
public sealed class EsquemaTeste(IOptionsMonitor<AuthenticationSchemeOptions> opcoes, ILoggerFactory logs, UrlEncoder codificador)
    : AuthenticationHandler<AuthenticationSchemeOptions>(opcoes, logs, codificador)
{
    public const string Nome = "Teste";

    public const string Cabecalho = "X-Teste-Esquema";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.ContainsKey(Cabecalho))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var identidade = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())], Nome);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identidade), Nome)));
    }
}
