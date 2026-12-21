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

/// <summary>Endpoints do próprio utilizador: <c>GET eu</c>, <c>POST eu/palavra-passe</c> e o email valem com a palavra-passe temporária; <c>GET eu/metodos</c> e <c>DELETE eu/palavra-passe</c> não.</summary>
internal static class EuEndpoints
{
    internal const string MensagemConflito = "A conta foi alterada entretanto. Tente de novo.";
    private const string MensagemBloqueada = "A conta está temporariamente bloqueada por excesso de tentativas falhadas. Tente de novo mais tarde.";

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

        // Grupo à parte: com a palavra-passe temporária não se vêem nem se retiram formas de entrar.
        var formas = v1.MapGroup("/seguranca/eu").Exigir(new ExigenciaPedido()).WithTags("Segurança — Eu");
        formas.MapGet("/metodos", MetodosAsync)
            .WithSummary("Ver as formas de entrar")
            .WithDescription("Devolve se a conta tem palavra-passe e as chaves de acesso e logins externos activos que contam na instalação.")
            .Produces<RespostaMetodosEu>(StatusCodes.Status200OK);
        formas.MapDelete("/palavra-passe", RetirarPalavraPasseAsync)
            .WithSummary("Retirar a palavra-passe")
            .WithDescription("Retira a palavra-passe se a conta ficar com outra forma de entrar; exige sessão recente e devolve um novo par de tokens.")
            .Produces<AccessTokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ExigeSessaoRecente();
    }

    private static async Task<IResult> MetodosAsync(ClaimsPrincipal quem, SiGestaoDbContext contexto, UserManager<Utilizador> utilizadores, OpcoesIdentidade opcoes, CancellationToken ct)
    {
        _ = Guid.TryParse(utilizadores.GetUserId(quem), out var id);
        var palavraPasse = await contexto.Set<Utilizador>().AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => (bool?)(u.HashPalavraPasse != null))
            .FirstOrDefaultAsync(ct);
        if (palavraPasse is null)
        {
            return Recusar(StatusCodes.Status401Unauthorized, AutenticacaoEndpoints.MensagemRenovacao);
        }

        IReadOnlyList<RespostaChaveAcesso> chaves = opcoes.ChavesAcesso is null
            ? []
            : await contexto.Set<ChaveAcesso>().AsNoTracking()
                .Where(c => c.UtilizadorId == id)
                .OrderBy(c => c.CriadaEm).ThenBy(c => c.Id)
                .Select(c => new RespostaChaveAcesso(c.Id, c.Nome, c.CriadaEm, c.UltimaUtilizacaoEm))
                .ToListAsync(ct);

        var logins = await LoginsActivosAsync(contexto, id, opcoes, ct);
        return TypedResults.Ok(new RespostaMetodosEu(palavraPasse.Value, chaves, logins));
    }

    // Poucas linhas: o filtro por fornecedor faz-se em memória.
    internal static async Task<IReadOnlyList<RespostaLoginExterno>> LoginsActivosAsync(SiGestaoDbContext contexto, Guid utilizadorId, OpcoesIdentidade opcoes, CancellationToken ct)
    {
        var logins = await contexto.Set<LoginExterno>().AsNoTracking()
            .Where(l => l.UtilizadorId == utilizadorId && l.RemovidoEm == null)
            .OrderBy(l => l.CriadoEm).ThenBy(l => l.Id)
            .Select(l => new RespostaLoginExterno(l.Id, l.Fornecedor, l.Email, l.CriadoEm, l.UltimaUtilizacaoEm))
            .ToListAsync(ct);
        var activos = opcoes.FornecedoresActivos;
        return [.. logins.Where(l => activos.Contains(l.Fornecedor))];
    }

    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, Description = "A conta foi alterada entretanto ou ficaria sem outra forma de entrar.")]
    private static async Task<IResult> RetirarPalavraPasseAsync(
        [FromBody] PedidoRetirarPalavraPasse pedido,
        ClaimsPrincipal quem,
        SiGestaoDbContext contexto,
        UserManager<Utilizador> utilizadores,
        SignInManager<Utilizador> sessoes,
        IPasswordHasher<Utilizador> cifrador,
        OpcoesIdentidade opcoes,
        FilaEmail fila,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(pedido.PalavraPasseActual))
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique a palavra-passe actual.");
        }

        if (await utilizadores.GetUserAsync(quem) is not { } utilizador)
        {
            return Recusar(StatusCodes.Status401Unauthorized, AutenticacaoEndpoints.MensagemRenovacao);
        }

        if (utilizador.HashPalavraPasse is not { } conferido)
        {
            return Recusar(StatusCodes.Status409Conflict, "A conta não tem palavra-passe.");
        }

        if (await utilizadores.IsLockedOutAsync(utilizador))
        {
            return Recusar(StatusCodes.Status400BadRequest, MensagemBloqueada);
        }

        if (cifrador.VerifyHashedPassword(utilizador, conferido, pedido.PalavraPasseActual) == PasswordVerificationResult.Failed)
        {
            await utilizadores.AccessFailedAsync(utilizador);
            return Recusar(StatusCodes.Status400BadRequest, "A palavra-passe actual está errada.");
        }

        Utilizador? retirado = null;
        var recusa = await contexto.Database.CreateExecutionStrategy().ExecuteAsync<IResult?>(async ct =>
        {
            contexto.ChangeTracker.Clear();
            await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
            try
            {
                var relido = await GestorFormasEntrada.BloquearParaRetirarAsync(contexto, utilizador.Id, opcoes.ChavesAcesso is not null, opcoes.FornecedoresActivos, ct);
                if (!string.Equals(relido.HashPalavraPasse, conferido, StringComparison.Ordinal))
                {
                    return Recusar(StatusCodes.Status409Conflict, MensagemConflito);
                }

                var resultado = await utilizadores.RemovePasswordAsync(relido);
                if (!resultado.Succeeded)
                {
                    return resultado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure))
                        ? Recusar(StatusCodes.Status409Conflict, MensagemConflito)
                        : Recusar(StatusCodes.Status400BadRequest, string.Join(' ', resultado.Errors.Select(e => e.Description)));
                }

                await transaccao.CommitAsync(ct);
                retirado = relido;
                return null;
            }
            catch (InvalidOperationException e) when (e.Message == GestorFormasEntrada.MensagemUltimaFormaEntrada)
            {
                return Recusar(StatusCodes.Status409Conflict, e.Message);
            }
            catch (ArgumentException e) when (e.ParamName == "utilizadorId")
            {
                return Recusar(StatusCodes.Status401Unauthorized, AutenticacaoEndpoints.MensagemRenovacao);
            }
        }, ct);
        if (recusa is not null)
        {
            return recusa;
        }

        fila.Avisar(retirado!, e => ModelosEmail.PalavraPasseRetirada(e, retirado!.Nome));
        return await EntrarComTokensAsync(sessoes, retirado!, quem);
    }

    // Definir e retirar não são entrar: o momento de entrada mantém-se.
    internal static async Task<IResult> EntrarComTokensAsync(SignInManager<Utilizador> sessoes, Utilizador utilizador, ClaimsPrincipal quem)
    {
        var novo = await sessoes.CreateUserPrincipalAsync(utilizador);
        FabricaPrincipaisUtilizador.CopiarMomento(quem, novo);
        return TypedResults.SignIn(novo, authenticationScheme: IdentityConstants.BearerScheme);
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
        HttpContext http,
        CancellationToken ct)
    {
        if (await utilizadores.GetUserAsync(quem) is not { } utilizador)
        {
            return Recusar(StatusCodes.Status401Unauthorized, AutenticacaoEndpoints.MensagemRenovacao);
        }

        if (utilizador.HashPalavraPasse is null)
        {
            return await DefinirPalavraPasseAsync(pedido, utilizador, quem, utilizadores, sessoes, fila, http);
        }

        if (string.IsNullOrEmpty(pedido.PalavraPasseActual) || string.IsNullOrEmpty(pedido.PalavraPasseNova))
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique a palavra-passe actual e a nova.");
        }

        if (await utilizadores.IsLockedOutAsync(utilizador))
        {
            return Recusar(StatusCodes.Status400BadRequest, MensagemBloqueada);
        }

        // Confere-se sem gravar: o CheckPasswordAsync refaz e grava o hash antes de a nova ser validada.
        if (cifrador.VerifyHashedPassword(utilizador, utilizador.HashPalavraPasse, pedido.PalavraPasseActual) == PasswordVerificationResult.Failed)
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
                ? Recusar(StatusCodes.Status409Conflict, MensagemConflito)
                : Recusar(StatusCodes.Status400BadRequest, string.Join(' ', resultado.Errors.Select(e => e.Description)));
        }

        fila.Avisar(utilizador, e => ModelosEmail.PalavraPasseMudada(e, utilizador.Nome));
        return TypedResults.SignIn(await sessoes.CreateUserPrincipalAsync(utilizador), authenticationScheme: IdentityConstants.BearerScheme);
    }

    // Conta sem palavra-passe: define-a, só com sessão recente e sem a actual.
    private static async Task<IResult> DefinirPalavraPasseAsync(
        PedidoMudarPalavraPasse pedido,
        Utilizador utilizador,
        ClaimsPrincipal quem,
        UserManager<Utilizador> utilizadores,
        SignInManager<Utilizador> sessoes,
        FilaEmail fila,
        HttpContext http)
    {
        if (!string.IsNullOrEmpty(pedido.PalavraPasseActual))
        {
            return Recusar(StatusCodes.Status400BadRequest, "Esta conta não tem palavra-passe: deixe a actual em branco.");
        }

        if (string.IsNullOrEmpty(pedido.PalavraPasseNova))
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique a palavra-passe nova.");
        }

        if (!PedidoMiddleware.EntrouHaPouco(http))
        {
            return Recusar(StatusCodes.Status403Forbidden, "Entre de novo para continuar.");
        }

        var resultado = await utilizadores.AddPasswordAsync(utilizador, pedido.PalavraPasseNova);
        if (!resultado.Succeeded)
        {
            return resultado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure))
                ? Recusar(StatusCodes.Status409Conflict, MensagemConflito)
                : Recusar(StatusCodes.Status400BadRequest, string.Join(' ', resultado.Errors.Select(e => e.Description)));
        }

        fila.Avisar(utilizador, e => ModelosEmail.PalavraPasseDefinida(e, utilizador.Nome));
        return await EntrarComTokensAsync(sessoes, utilizador, quem);
    }

    private static ProblemHttpResult Recusar(int estado, string detalhe) => TypedResults.Problem(detalhe, statusCode: estado);
}
