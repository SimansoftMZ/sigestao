using System.Security.Claims;

using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Endpoints do próprio utilizador: <c>GET eu</c> e <c>POST eu/palavra-passe</c>; valem com a palavra-passe temporária.</summary>
internal static class EuEndpoints
{
    public static void MapEu(this RouteGroupBuilder v1)
    {
        var grupo = v1.MapGroup("/seguranca/eu").Exigir(new ExigenciaPedido { PermitePalavraPasseTemporaria = true }).WithTags("Segurança — Eu");
        grupo.MapGet(string.Empty, ObterAsync)
            .WithSummary("Ver o próprio utilizador")
            .WithDescription("Devolve os dados do utilizador autenticado e as empresas a que tem acesso.")
            .Produces<RespostaEu>(StatusCodes.Status200OK);
        grupo.MapPost("/palavra-passe", MudarPalavraPasseAsync)
            .WithSummary("Mudar a palavra-passe")
            .WithDescription("Muda a palavra-passe do utilizador autenticado e devolve um novo par de tokens.")
            .Produces<AccessTokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict);
        grupo.MapPost("/email/confirmar", PedirConfirmacaoEmailAsync)
            .WithSummary("Pedir o link de confirmação do email")
            .WithDescription("Envia para o email do utilizador autenticado um link de confirmação; no máximo 3 por hora.")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ExigeEnvioEmail();
    }

    private static async Task<IResult> PedirConfirmacaoEmailAsync(ClaimsPrincipal quem, UserManager<Utilizador> utilizadores, LimitesPedidos limites, FilaEmail fila, OpcoesEmail opcoes, HttpContext contexto)
    {
        if (await utilizadores.GetUserAsync(quem) is not { Email: { } email } utilizador)
        {
            return Recusar(StatusCodes.Status401Unauthorized, AutenticacaoEndpoints.MensagemRenovacao);
        }

        // Antes do limitador: quem já confirmou não gasta o limite.
        if (utilizador.EmailConfirmado)
        {
            return Recusar(StatusCodes.Status409Conflict, "O email já está confirmado.");
        }

        if (!limites.TentarEnvioAutenticado($"utilizador:{utilizador.Id:N}", out var esperar))
        {
            return LimitesPedidos.Recusar(contexto, esperar);
        }

        var token = await utilizadores.GenerateEmailConfirmationTokenAsync(utilizador);
        var link = ModelosEmail.Link(opcoes, "/email/confirmar", ("utilizador", utilizador.Id.ToString()), ("token", token));
        fila.Enfileirar(ModelosEmail.ConfirmacaoEmail(email, utilizador.Nome, link));
        return TypedResults.Accepted((string?)null);
    }

    private static async Task<IResult> ObterAsync(ClaimsPrincipal quem, SiGestaoDbContext contexto, UserManager<Utilizador> utilizadores, CancellationToken ct)
    {
        _ = Guid.TryParse(utilizadores.GetUserId(quem), out var id);
        var utilizador = await contexto.Set<Utilizador>().AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new { u.Nome, u.Email, u.AdministradorInstalacao, u.MudarPalavraPasse })
            .FirstOrDefaultAsync(ct);
        if (utilizador is null)
        {
            return TypedResults.Problem(AutenticacaoEndpoints.MensagemRenovacao, statusCode: StatusCodes.Status401Unauthorized);
        }

        var filtro = new[] { ModeloExtensions.FiltroEmpresa };
        var empresas = await (
            from a in contexto.Set<Acesso>().IgnoreQueryFilters(filtro).AsNoTracking()
            where a.UtilizadorId == id
            join p in contexto.Set<Perfil>().IgnoreQueryFilters(filtro) on new { a.EmpresaId, a.PerfilId } equals new { p.EmpresaId, PerfilId = p.Id }
            join e in contexto.Set<Empresa>() on a.EmpresaId equals e.Id
            orderby e.Nome, e.Id
            select new RespostaEuEmpresa(e.Id, e.Nome, p.Nome, p.Administrador)).ToListAsync(ct);

        return TypedResults.Ok(new RespostaEu(id, utilizador.Nome, utilizador.Email, utilizador.AdministradorInstalacao, utilizador.MudarPalavraPasse, empresas));
    }

    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, Description = "A conta foi alterada entretanto; tente de novo.")]
    private static async Task<IResult> MudarPalavraPasseAsync(
        PedidoMudarPalavraPasse pedido,
        ClaimsPrincipal quem,
        UserManager<Utilizador> utilizadores,
        SignInManager<Utilizador> sessoes,
        IPasswordHasher<Utilizador> cifrador,
        IUserStore<Utilizador> loja,
        FilaEmail fila,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(pedido.PalavraPasseActual) || string.IsNullOrEmpty(pedido.PalavraPasseNova))
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique a palavra-passe actual e a nova.");
        }

        if (await utilizadores.GetUserAsync(quem) is not { } utilizador)
        {
            return Recusar(StatusCodes.Status401Unauthorized, AutenticacaoEndpoints.MensagemRenovacao);
        }

        if (await utilizadores.IsLockedOutAsync(utilizador))
        {
            return Recusar(StatusCodes.Status400BadRequest, "A conta está temporariamente bloqueada por excesso de tentativas falhadas. Tente de novo mais tarde.");
        }

        // Confere-se sem gravar: o CheckPasswordAsync refaz e grava o hash antes de a nova ser validada.
        if (utilizador.HashPalavraPasse is null
            || cifrador.VerifyHashedPassword(utilizador, utilizador.HashPalavraPasse, pedido.PalavraPasseActual) == PasswordVerificationResult.Failed)
        {
            await utilizadores.AccessFailedAsync(utilizador);
            return Recusar(StatusCodes.Status400BadRequest, "A palavra-passe actual está errada.");
        }

        if (string.Equals(pedido.PalavraPasseActual, pedido.PalavraPasseNova, StringComparison.Ordinal))
        {
            return Recusar(StatusCodes.Status400BadRequest, "A palavra-passe nova tem de ser diferente da actual.");
        }

        // Em memória (o store não grava); o ChangePasswordAsync grava o hash, o carimbo, as tentativas e esta marca num só SaveChanges.
        await ((IUserLockoutStore<Utilizador>)loja).ResetAccessFailedCountAsync(utilizador, ct);
        utilizador.MudarPalavraPasse = false;
        var resultado = await utilizadores.ChangePasswordAsync(utilizador, pedido.PalavraPasseActual, pedido.PalavraPasseNova);
        if (!resultado.Succeeded)
        {
            return resultado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure))
                ? Recusar(StatusCodes.Status409Conflict, "A conta foi alterada entretanto. Tente de novo.")
                : Recusar(StatusCodes.Status400BadRequest, string.Join(' ', resultado.Errors.Select(e => e.Description)));
        }

        fila.Avisar(utilizador, e => ModelosEmail.PalavraPasseMudada(e, utilizador.Nome));
        return TypedResults.SignIn(await sessoes.CreateUserPrincipalAsync(utilizador), authenticationScheme: IdentityConstants.BearerScheme);
    }

    private static ProblemHttpResult Recusar(int estado, string detalhe) => TypedResults.Problem(detalhe, statusCode: estado);
}
