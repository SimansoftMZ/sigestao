using System.Globalization;
using System.Security.Claims;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Junta aos tokens a afirmação <c>momento_entrada</c> (segundos Unix UTC), que a sessão recente confere.</summary>
internal sealed class FabricaPrincipaisUtilizador(UserManager<Utilizador> utilizadores, IOptions<IdentityOptions> opcoes, TimeProvider relogio)
    : UserClaimsPrincipalFactory<Utilizador>(utilizadores, opcoes)
{
    public const string MomentoEntrada = "momento_entrada";

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(Utilizador utilizador)
    {
        var identidade = await base.GenerateClaimsAsync(utilizador);
        identidade.AddClaim(new Claim(
            MomentoEntrada,
            relogio.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            ClaimValueTypes.Integer64));
        return identidade;
    }

    /// <summary>Faz o <paramref name="destino"/> ficar com o momento de entrada da <paramref name="origem"/>, ou sem ele se a origem não o tiver.</summary>
    public static void CopiarMomento(ClaimsPrincipal origem, ClaimsPrincipal destino)
    {
        foreach (var identidade in destino.Identities)
        {
            foreach (var afirmacao in identidade.FindAll(MomentoEntrada).ToList())
            {
                identidade.RemoveClaim(afirmacao);
            }
        }

        if (origem.FindFirst(MomentoEntrada) is { } momento)
        {
            ((ClaimsIdentity)destino.Identity!).AddClaim(new Claim(momento.Type, momento.Value, momento.ValueType));
        }
    }
}
