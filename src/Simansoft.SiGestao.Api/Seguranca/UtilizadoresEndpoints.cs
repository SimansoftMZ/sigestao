using System.Security.Claims;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Endpoints dos utilizadores da instalação, só para o administrador da instalação.</summary>
internal static class UtilizadoresEndpoints
{
    private const string MensagemVersao = "O utilizador foi alterado entretanto; leia-o de novo.";

    public static void MapUtilizadores(this RouteGroupBuilder v1)
    {
        var grupo = v1.MapGroup("/seguranca/utilizadores").ExigeAdministradorInstalacao().WithTags("Segurança — Utilizadores");
        grupo.MapGet(string.Empty, ListarAsync)
            .WithSummary("Listar os utilizadores")
            .WithDescription("Devolve todos os utilizadores da instalação, por nome, sem segredos.")
            .Produces<IReadOnlyList<RespostaUtilizador>>(StatusCodes.Status200OK);
        grupo.MapPost(string.Empty, CriarAsync)
            .WithSummary("Criar um utilizador")
            .WithDescription("Cria o utilizador com uma palavra-passe temporária, que ele muda na primeira entrada.")
            .Produces<RespostaUtilizador>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict);
        grupo.MapPut("/{id:guid}", AlterarAsync)
            .WithSummary("Alterar um utilizador")
            .WithDescription("Altera o nome, o estado activo e a marca de administrador da instalação; a versão tem de ser a lida. Desactivar termina as sessões.")
            .Produces<RespostaUtilizador>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        grupo.MapPut("/{id:guid}/palavra-passe", RedefinirPalavraPasseAsync)
            .WithSummary("Redefinir a palavra-passe")
            .WithDescription("Define uma palavra-passe temporária, desbloqueia a conta e termina as sessões do utilizador.")
            .Produces<RespostaUtilizador>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<IResult> ListarAsync(SiGestaoDbContext contexto, CancellationToken ct)
    {
        IReadOnlyList<RespostaUtilizador> utilizadores = await contexto.Set<Utilizador>().AsNoTracking()
            .OrderBy(u => u.Nome).ThenBy(u => u.Id)
            .Select(u => new RespostaUtilizador(u.Id, u.Nome, u.Email, u.Activo, u.AdministradorInstalacao, u.MudarPalavraPasse, u.Versao))
            .ToListAsync(ct);
        return TypedResults.Ok(utilizadores);
    }

    private static async Task<IResult> CriarAsync(PedidoCriarUtilizador pedido, SiGestaoDbContext contexto, UserManager<Utilizador> utilizadores, CancellationToken ct)
    {
        if (pedido.Nome is null || pedido.Email is null || pedido.PalavraPasse is null)
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique o nome, o email e a palavra-passe.");
        }

        Utilizador utilizador;
        try
        {
            utilizador = new Utilizador(pedido.Nome, pedido.Email, pedido.AdministradorInstalacao);
        }
        catch (ArgumentException e)
        {
            return Recusar(StatusCodes.Status400BadRequest, Recusa.Mensagem(e));
        }

        utilizador.MudarPalavraPasse = true;
        IdentityResult resultado;
        try
        {
            resultado = await utilizadores.CreateAsync(utilizador, pedido.PalavraPasse);
        }
        catch (DbUpdateException e) when (e is not DbUpdateConcurrencyException)
        {
            // Corrida entre dois pedidos com o mesmo email: o perdedor relê e responde 409; sem repetido, a excepção sobe (500).
            if (await contexto.Set<Utilizador>().AsNoTracking().AnyAsync(u => u.EmailNormalizado == utilizador.EmailNormalizado, ct))
            {
                return EmailRepetido();
            }

            throw;
        }

        if (!resultado.Succeeded)
        {
            return RecusarCriacao(resultado, "Já existe um utilizador com este email.");
        }

        return TypedResults.Created((string?)null, Resposta(utilizador));
    }

    private static async Task<IResult> AlterarAsync(Guid id, PedidoAlterarUtilizador pedido, SiGestaoDbContext contexto, CancellationToken ct)
    {
        if (pedido.Nome is null)
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique o nome.");
        }

        return await contexto.Database.CreateExecutionStrategy().ExecuteAsync<IResult>(async ct =>
        {
            await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
            try
            {
                var utilizador = await GestorAcessos.AlterarUtilizadorAsync(contexto, id, pedido.Versao, pedido.Nome, pedido.Activo, pedido.AdministradorInstalacao, ct);
                await transaccao.CommitAsync(ct);
                return TypedResults.Ok(Resposta(utilizador));
            }
            catch (ArgumentException e) when (e.ParamName == "utilizadorId")
            {
                return Recusar(StatusCodes.Status404NotFound, "O utilizador não existe.");
            }
            catch (ArgumentException e) when (e.ParamName == "nome")
            {
                return Recusar(StatusCodes.Status400BadRequest, Recusa.Mensagem(e));
            }
            catch (InvalidOperationException e) when (e.Message == GestorAcessos.MensagemUltimoAdministradorInstalacao)
            {
                return Recusar(StatusCodes.Status409Conflict, e.Message);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Recusar(StatusCodes.Status409Conflict, MensagemVersao);
            }
        }, ct);
    }

    private static async Task<IResult> RedefinirPalavraPasseAsync(
        Guid id,
        PedidoRedefinirPalavraPasse pedido,
        ClaimsPrincipal quem,
        SiGestaoDbContext contexto,
        UserManager<Utilizador> utilizadores,
        IUserStore<Utilizador> loja,
        FilaEmail fila,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(pedido.PalavraPasse))
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique a palavra-passe.");
        }

        if (await utilizadores.FindByIdAsync(id.ToString()) is not { } utilizador)
        {
            return Recusar(StatusCodes.Status404NotFound, "O utilizador não existe.");
        }

        // Sem empresa, mesmo que o pedido traga X-Empresa: a operação é da instalação.
        return await RedefinirAsync(contexto, null, utilizador, pedido.PalavraPasse, utilizadores, loja, fila, (await utilizadores.GetUserAsync(quem))?.Nome ?? string.Empty, ct) ?? (IResult)TypedResults.Ok(Resposta(utilizador));
    }

    /// <summary>Redefine a palavra-passe como temporária, desbloqueia a conta e termina as sessões; devolve a recusa, ou nulo se correu bem.</summary>
    internal static async Task<ProblemHttpResult?> RedefinirAsync(
        SiGestaoDbContext contexto,
        Guid? empresaId,
        Utilizador utilizador,
        string palavraPasse,
        UserManager<Utilizador> utilizadores,
        IUserStore<Utilizador> loja,
        FilaEmail fila,
        string autor,
        CancellationToken ct)
    {
        // Confere-se sem gravar nem tocar no bloqueio.
        if (utilizador.HashPalavraPasse is not null
            && utilizadores.PasswordHasher.VerifyHashedPassword(utilizador, utilizador.HashPalavraPasse, palavraPasse) != PasswordVerificationResult.Failed)
        {
            return Recusar(StatusCodes.Status400BadRequest, "A palavra-passe nova tem de ser diferente da actual.");
        }

        var erros = new List<IdentityError>();
        foreach (var validador in utilizadores.PasswordValidators)
        {
            erros.AddRange((await validador.ValidateAsync(utilizadores, utilizador, palavraPasse)).Errors);
        }

        if (erros.Count > 0)
        {
            return Recusar(StatusCodes.Status400BadRequest, Descricoes(IdentityResult.Failed([.. erros])));
        }

        GestorAuditoria.Registar(contexto, "Seguranca.PalavraPasseRedefinida", utilizador.Id, empresaId);

        // Em memória (o store não grava); o UpdateSecurityStampAsync grava tudo num só SaveChanges e termina as sessões.
        await ((IUserPasswordStore<Utilizador>)loja).SetPasswordHashAsync(utilizador, utilizadores.PasswordHasher.HashPassword(utilizador, palavraPasse), ct);
        var bloqueio = (IUserLockoutStore<Utilizador>)loja;
        await bloqueio.ResetAccessFailedCountAsync(utilizador, ct);
        await bloqueio.SetLockoutEndDateAsync(utilizador, null, ct);
        utilizador.MudarPalavraPasse = true;
        var resultado = await utilizadores.UpdateSecurityStampAsync(utilizador);
        if (!resultado.Succeeded)
        {
            // Sem isto, o evento e o utilizador alterado iam na gravação seguinte do pedido.
            contexto.ChangeTracker.Clear();
            return resultado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure))
                ? Recusar(StatusCodes.Status409Conflict, MensagemVersao)
                : Recusar(StatusCodes.Status400BadRequest, Descricoes(resultado));
        }

        fila.Avisar(utilizador, e => ModelosEmail.PalavraPasseRedefinida(e, utilizador.Nome, autor));
        return null;
    }

    private static RespostaUtilizador Resposta(Utilizador u) =>
        new(u.Id, u.Nome, u.Email, u.Activo, u.AdministradorInstalacao, u.MudarPalavraPasse, u.Versao);

    private static string Descricoes(IdentityResult resultado) => string.Join(' ', resultado.Errors.Select(e => e.Description));

    // Traduz a falha do CreateAsync: duplicado 409; email inválido 400 sem o email (a descrição traz-o); o resto 400 com as descrições.
    internal static ProblemHttpResult RecusarCriacao(IdentityResult resultado, string mensagemDuplicado) =>
        resultado.Errors.Any(e => e.Code.StartsWith("Duplicate", StringComparison.Ordinal))
            ? Recusar(StatusCodes.Status409Conflict, mensagemDuplicado)
            : resultado.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.InvalidEmail) or nameof(IdentityErrorDescriber.InvalidUserName))
                ? Recusar(StatusCodes.Status400BadRequest, "O email é inválido.")
                : Recusar(StatusCodes.Status400BadRequest, Descricoes(resultado));

    private static ProblemHttpResult EmailRepetido() => Recusar(StatusCodes.Status409Conflict, "Já existe um utilizador com este email.");

    private static ProblemHttpResult Recusar(int estado, string detalhe) => TypedResults.Problem(detalhe, statusCode: estado);
}
