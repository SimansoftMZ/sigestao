using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Endpoints <c>entrar</c> e <c>renovar</c>, anónimos; os tokens emitem-se sempre pelo <see cref="SignInManager{TUser}"/>.</summary>
internal static class AutenticacaoEndpoints
{
    private const string MensagemGenerica = "O email ou a palavra-passe estão errados, ou a conta está temporariamente bloqueada.";
    internal const string MensagemRenovacao = "A sessão terminou. Entre de novo.";

    // Hash fixo, calculado uma vez, para igualar o tempo de resposta quando não se confere a palavra-passe: email desconhecido, utilizador inactivo, sem palavra-passe ou conta bloqueada.
    private static readonly Utilizador Isco = new("Isco", "isco@exemplo.invalid");
    private static string? _hashIsco;

    public static void MapAutenticacao(this RouteGroupBuilder v1)
    {
        var grupo = v1.MapGroup("/seguranca/autenticacao").AllowAnonymous().WithTags("Segurança — Autenticação");
        grupo.MapPost("/entrar", EntrarAsync)
            .WithSummary("Entrar")
            .WithDescription("Autentica com o email e a palavra-passe e devolve o token de acesso e o de renovação.")
            .Produces<AccessTokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .RequireRateLimiting(LimitesPedidos.Autenticacao)
            .ComCaptcha();
        grupo.MapPost("/renovar", RenovarAsync)
            .WithSummary("Renovar a sessão")
            .WithDescription("Troca o token de renovação por um novo par de tokens, se a sessão ainda for válida.")
            .Produces<AccessTokenResponse>(StatusCodes.Status200OK)
            .RequireRateLimiting(LimitesPedidos.Autenticacao)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        grupo.MapGet("/metodos", (OpcoesIdentidade o) => TypedResults.Ok(Metodos(o)))
            .WithSummary("Formas de entrar disponíveis")
            .WithDescription("Diz que formas de entrar a instalação tem configuradas e, para cada fornecedor externo, os client ID que aceita. Nunca devolve segredos.")
            .Produces<RespostaMetodosAutenticacao>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(LimitesPedidos.Autenticacao);
        grupo.MapPost("/confirmar-email", ConfirmarEmailAsync)
            .WithSummary("Confirmar o email")
            .WithDescription("Confirma o email com o utilizador e o token do link recebido. Termina as sessões abertas do utilizador.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(LimitesPedidos.Publico)
            .ExigeEnvioEmail();
        grupo.MapPost("/recuperar", RecuperarAsync)
            .WithSummary("Pedir a recuperação da palavra-passe")
            .WithDescription("Envia o link de recuperação se o email for de uma conta activa e confirmada; responde sempre 202, para não revelar que contas existem. No máximo 3 por hora por email.")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(LimitesPedidos.Publico)
            .ComCaptcha()
            .ExigeEnvioEmail();
        grupo.MapPost("/redefinir", RedefinirAsync)
            .WithSummary("Redefinir a palavra-passe com o link")
            .WithDescription("Define a palavra-passe nova com o utilizador e o token do link, desbloqueia a conta e termina todas as sessões.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(LimitesPedidos.Publico)
            .ExigeEnvioEmail();
    }

    private static RespostaMetodosAutenticacao Metodos(OpcoesIdentidade o)
    {
        // Pela ordem de FormaEntrada.
        var fornecedores = new List<RespostaFornecedorExterno>();
        if (o.Microsoft is { } microsoft)
        {
            fornecedores.Add(new(nameof(FormaEntrada.Microsoft), [microsoft.ClientId]));
        }

        if (o.Google is { } google)
        {
            fornecedores.Add(new(nameof(FormaEntrada.Google), google.ClientIds));
        }

        if (o.Apple is { } apple)
        {
            fornecedores.Add(new(nameof(FormaEntrada.Apple), apple.ClientIds));
        }

        if (o.Facebook is { } facebook)
        {
            fornecedores.Add(new(nameof(FormaEntrada.Facebook), [facebook.AppId]));
        }

        return new RespostaMetodosAutenticacao(true, o.ChavesAcesso is not null, fornecedores);
    }

    private static async Task<IResult> RecuperarAsync(PedidoRecuperarPalavraPasse pedido, UserManager<Utilizador> utilizadores, LimitesPedidos limites, FilaEmail fila, OpcoesEmail opcoes, HttpContext contexto)
    {
        if (string.IsNullOrEmpty(pedido.Email))
        {
            return TypedResults.Problem("Indique o email.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (!PodePesquisar(utilizadores, pedido.Email))
        {
            return TypedResults.Accepted((string?)null);
        }

        // Antes de procurar, e também para emails sem conta: o 429 não revela nada.
        if (!limites.TentarEnvioPublico($"email:{utilizadores.NormalizeEmail(pedido.Email)}", out var esperar))
        {
            return LimitesPedidos.Recusar(contexto, esperar);
        }

        if (await utilizadores.FindByEmailAsync(pedido.Email) is { Activo: true, EmailConfirmado: true, Email: { } email } utilizador)
        {
            var token = await utilizadores.GeneratePasswordResetTokenAsync(utilizador);
            var link = ModelosEmail.Link(opcoes, "/palavra-passe/redefinir", ("utilizador", utilizador.Id.ToString()), ("token", token));
            fila.Enfileirar(ModelosEmail.Recuperacao(email, utilizador.Nome, link));
        }

        return TypedResults.Accepted((string?)null);
    }

    private static async Task<IResult> RedefinirAsync(PedidoConcluirRecuperacao pedido, UserManager<Utilizador> utilizadores, IUserStore<Utilizador> loja, FilaEmail fila, CancellationToken ct)
    {
        // Sempre a mesma resposta, para não dizer se o utilizador existe.
        var invalido = TypedResults.Problem("O link de recuperação é inválido ou expirou.", statusCode: StatusCodes.Status400BadRequest);
        if (string.IsNullOrEmpty(pedido.Token)
            || string.IsNullOrEmpty(pedido.PalavraPasse)
            || await utilizadores.FindByIdAsync(pedido.UtilizadorId.ToString()) is not { Activo: true } utilizador)
        {
            return invalido;
        }

        // Em memória (o store não grava); o ResetPasswordAsync grava tudo num só SaveChanges.
        var bloqueio = (IUserLockoutStore<Utilizador>)loja;
        await bloqueio.ResetAccessFailedCountAsync(utilizador, ct);
        await bloqueio.SetLockoutEndDateAsync(utilizador, null, ct);
        utilizador.MudarPalavraPasse = false;
        var resultado = await utilizadores.ResetPasswordAsync(utilizador, pedido.Token, pedido.PalavraPasse);
        if (!resultado.Succeeded)
        {
            if (resultado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
            {
                return TypedResults.Problem("A conta foi alterada entretanto. Tente de novo.", statusCode: StatusCodes.Status409Conflict);
            }

            return resultado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken))
                ? invalido
                : TypedResults.Problem(string.Join(' ', resultado.Errors.Select(e => e.Description)), statusCode: StatusCodes.Status400BadRequest);
        }

        fila.Avisar(utilizador, e => ModelosEmail.PalavraPasseMudada(e, utilizador.Nome));
        return TypedResults.NoContent();
    }

    private static async Task<IResult> ConfirmarEmailAsync(PedidoConfirmarEmail pedido, UserManager<Utilizador> utilizadores)
    {
        // Sempre a mesma resposta, para não dizer se o utilizador existe.
        var invalido = TypedResults.Problem("O link de confirmação é inválido ou expirou.", statusCode: StatusCodes.Status400BadRequest);
        if (string.IsNullOrEmpty(pedido.Token)
            || await utilizadores.FindByIdAsync(pedido.UtilizadorId.ToString()) is not { Activo: true } utilizador)
        {
            return invalido;
        }

        var resultado = await utilizadores.ConfirmEmailAsync(utilizador, pedido.Token);
        if (resultado.Succeeded)
        {
            return TypedResults.NoContent();
        }

        return resultado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure))
            ? TypedResults.Problem("A conta foi alterada entretanto. Tente de novo.", statusCode: StatusCodes.Status409Conflict)
            : invalido;
    }

    private static async Task<IResult> EntrarAsync(
        PedidoEntrar pedido,
        UserManager<Utilizador> utilizadores,
        SignInManager<Utilizador> sessoes,
        IPasswordHasher<Utilizador> hasher,
        LimitesPedidos limites,
        HttpContext contexto)
    {
        if (string.IsNullOrEmpty(pedido.Email) || string.IsNullOrEmpty(pedido.PalavraPasse))
        {
            return TypedResults.Problem("Indique o email e a palavra-passe.", statusCode: StatusCodes.Status400BadRequest);
        }

        // A reserva antes de verificar impede ultrapassar o limite em pedidos simultâneos; só as falhas a contam.
        using var reserva = limites.FalhasEntrada.Reservar(ChaveIp.De(contexto.Connection.RemoteIpAddress), out var esperar);
        if (reserva is null)
        {
            return LimitesPedidos.Recusar(contexto, esperar);
        }

        // Um email impossível de pesquisar (normalizador recusa-o ou tem '\0') conta como inexistente.
        var utilizador = PodePesquisar(utilizadores, pedido.Email)
            ? await utilizadores.FindByEmailAsync(pedido.Email)
            : null;
        if (utilizador is null
            || !utilizador.Activo
            || !await utilizadores.HasPasswordAsync(utilizador)
            || await utilizadores.IsLockedOutAsync(utilizador))
        {
            _hashIsco ??= hasher.HashPassword(Isco, "isco-sem-significado");
            hasher.VerifyHashedPassword(Isco, _hashIsco, pedido.PalavraPasse);
            reserva.Contar();
            return Recusar(MensagemGenerica);
        }

        sessoes.AuthenticationScheme = IdentityConstants.BearerScheme;
        var resultado = await sessoes.PasswordSignInAsync(utilizador, pedido.PalavraPasse, isPersistent: false, lockoutOnFailure: true);

        // O handler bearer já escreveu a resposta de sucesso; qualquer outro resultado (incluindo bloqueio por corrida) responde a genérica.
        if (resultado.Succeeded)
        {
            return TypedResults.Empty;
        }

        reserva.Contar();
        return Recusar(MensagemGenerica);
    }

    internal static bool PodePesquisar(UserManager<Utilizador> utilizadores, string email)
    {
        try
        {
            return !email.Contains('\0') && utilizadores.NormalizeEmail(email) is not null;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static async Task<IResult> RenovarAsync(
        PedidoRenovar pedido,
        SignInManager<Utilizador> sessoes,
        IOptionsMonitor<BearerTokenOptions> opcoes,
        TimeProvider relogio)
    {
        if (string.IsNullOrEmpty(pedido.TokenRenovacao))
        {
            return TypedResults.Problem("Indique o token de renovação.", statusCode: StatusCodes.Status400BadRequest);
        }

        var bilhete = opcoes.Get(IdentityConstants.BearerScheme).RefreshTokenProtector.Unprotect(pedido.TokenRenovacao);
        if (bilhete?.Properties.ExpiresUtc is not { } expira || relogio.GetUtcNow() >= expira)
        {
            return Recusar(MensagemRenovacao);
        }

        if (await sessoes.ValidateSecurityStampAsync(bilhete.Principal) is not { } utilizador
            || !await sessoes.CanSignInAsync(utilizador))
        {
            return Recusar(MensagemRenovacao);
        }

        // A renovação não refresca o momento de entrada.
        var novo = await sessoes.CreateUserPrincipalAsync(utilizador);
        FabricaPrincipaisUtilizador.CopiarMomento(bilhete.Principal, novo);
        return TypedResults.SignIn(novo, authenticationScheme: IdentityConstants.BearerScheme);
    }

    private static ProblemHttpResult Recusar(string mensagem) =>
        TypedResults.Problem(mensagem, statusCode: StatusCodes.Status401Unauthorized);
}
