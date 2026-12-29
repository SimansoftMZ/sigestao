using System.Security.Claims;
using System.Text;

using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Externos;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Associar, listar e remover os logins externos do próprio utilizador. Não valem com a palavra-passe temporária.</summary>
internal static class LoginsExternosEndpoints
{
    internal const string MensagemCampos = "Indique o fornecedor, o token e o nonce.";
    internal const string MensagemIndisponivel = "O fornecedor não respondeu. Tente de novo dentro de momentos.";
    internal const string MensagemRecusado = "O token do fornecedor não foi aceite. Peça um nonce novo e tente de novo.";
    internal const string MensagemJaAssociada = "Esta conta externa já está associada.";
    internal const string MensagemInexistente = "O login externo não existe.";

    internal const int MaximoToken = 16 * 1024;
    internal const int MaximoNonce = 1024;

    public static void MapLoginsExternos(this RouteGroupBuilder v1)
    {
        var grupo = v1.MapGroup("/seguranca/eu/logins-externos").Exigir(new ExigenciaPedido()).WithTags("Segurança — Logins externos");
        grupo.MapPost(string.Empty, AssociarAsync)
            .WithSummary("Associar um login externo")
            .WithDescription("Valida o ID token e o nonce do fornecedor e associa a conta externa ao utilizador; exige sessão recente e avisa o utilizador por email. Um login removido reactiva-se. O Facebook aceita o token de acesso clássico ou o ID token do Limited Login; o clássico também pede o nonce (que não vai no token) e, se o fornecedor não responder, dá 503.")
            .Produces<RespostaLoginExterno>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .ExigeSessaoRecente();
        grupo.MapGet(string.Empty, ListarAsync)
            .WithSummary("Listar os logins externos")
            .WithDescription("Devolve os logins externos activos do utilizador, de fornecedores ligados, sem a chave do fornecedor.")
            .Produces<IReadOnlyList<RespostaLoginExterno>>(StatusCodes.Status200OK);
        grupo.MapDelete("/{id:guid}", RemoverAsync)
            .WithSummary("Remover um login externo")
            .WithDescription("Remove o login se a conta ficar com outra forma de entrar; exige sessão recente, termina as outras sessões e devolve um novo par de tokens.")
            .Produces<AccessTokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ExigeSessaoRecente();
    }

    private static async Task<IResult> AssociarAsync(
        PedidoAssociarLoginExterno pedido,
        ClaimsPrincipal quem,
        SiGestaoDbContext contexto,
        UserManager<Utilizador> utilizadores,
        ValidadorTokensExternos validador,
        OpcoesIdentidade opcoes,
        FilaEmail fila,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(pedido.Fornecedor) || string.IsNullOrEmpty(pedido.Token) || string.IsNullOrEmpty(pedido.Nonce)
            || pedido.Token.Length > MaximoToken || pedido.Nonce.Length > MaximoNonce
            || !ValidadorTokensExternos.TentarFornecedor(pedido.Fornecedor, out var forma) || forma == FormaEntrada.ChaveAcesso)
        {
            return Recusar(StatusCodes.Status400BadRequest, MensagemCampos);
        }

        if (!opcoes.Activa(forma))
        {
            return Recusar(StatusCodes.Status404NotFound, ExigenciaFormaEntrada.Mensagem);
        }

        if (await utilizadores.GetUserAsync(quem) is not { } utilizador)
        {
            return Recusar(StatusCodes.Status401Unauthorized, AutenticacaoEndpoints.MensagemRenovacao);
        }

        IdentidadeExterna? validada;
        try
        {
            validada = await validador.ValidarAsync(forma, pedido.Token, pedido.Nonce, ct);
        }
        catch (FornecedorIndisponivelException)
        {
            return Recusar(StatusCodes.Status503ServiceUnavailable, MensagemIndisponivel);
        }

        if (validada is not { } identidade)
        {
            return Recusar(StatusCodes.Status400BadRequest, MensagemRecusado);
        }

        try
        {
            var resultado = await utilizadores.AddLoginAsync(utilizador, new InformacaoLoginExterno(identidade.Fornecedor, identidade.Chave, identidade.Email));
            if (!resultado.Succeeded)
            {
                if (resultado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.LoginAlreadyAssociated)))
                {
                    return Recusar(StatusCodes.Status409Conflict, MensagemJaAssociada);
                }

                return resultado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure))
                    ? Recusar(StatusCodes.Status409Conflict, EuEndpoints.MensagemConflito)
                    : Recusar(StatusCodes.Status400BadRequest, string.Join(' ', resultado.Errors.Select(e => e.Description)));
            }
        }
        catch (ArgumentException)
        {
            // O validador aceita, por exemplo, um sub com substituto UTF-16 isolado que o Core recusa.
            return Recusar(StatusCodes.Status400BadRequest, MensagemRecusado);
        }
        catch (Exception e) when (e is DbUpdateException or InvalidOperationException)
        {
            // Par gravado entretanto por outro pedido: o índice único recusa ao gravar, ou o store já o vê activo
            // depois da verificação do UserManager; qualquer outra falha segue.
            contexto.ChangeTracker.Clear();
            if (await ActivoAsync(contexto, identidade, ct))
            {
                return Recusar(StatusCodes.Status409Conflict, MensagemJaAssociada);
            }

            throw;
        }

        fila.Avisar(utilizador, e => ModelosEmail.FormaEntradaAssociada(e, utilizador.Nome, identidade.Fornecedor));
        var login = await LoginExterno.ProcurarPorChave(contexto.Set<LoginExterno>().AsNoTracking(), identidade.Fornecedor, identidade.Chave)
            .Select(l => new RespostaLoginExterno(l.Id, l.Fornecedor, l.Email, l.CriadoEm, l.UltimaUtilizacaoEm))
            .SingleAsync(ct);
        return TypedResults.Created((string?)null, login);
    }

    private static async Task<IResult> ListarAsync(ClaimsPrincipal quem, SiGestaoDbContext contexto, UserManager<Utilizador> utilizadores, OpcoesIdentidade opcoes, CancellationToken ct)
    {
        _ = Guid.TryParse(utilizadores.GetUserId(quem), out var id);
        return TypedResults.Ok(await EuEndpoints.LoginsActivosAsync(contexto, id, opcoes, ct));
    }

    private static async Task<IResult> RemoverAsync(
        Guid id,
        ClaimsPrincipal quem,
        SiGestaoDbContext contexto,
        UserManager<Utilizador> utilizadores,
        SignInManager<Utilizador> sessoes,
        OpcoesIdentidade opcoes,
        FilaEmail fila,
        CancellationToken ct)
    {
        if (!Guid.TryParse(utilizadores.GetUserId(quem), out var utilizadorId))
        {
            return Recusar(StatusCodes.Status401Unauthorized, AutenticacaoEndpoints.MensagemRenovacao);
        }

        // Antes da transacção: a forma a retirar conta sempre, por isso um login alheio, removido ou de fornecedor desligado não chega ao gestor.
        var activos = opcoes.FornecedoresActivos;
        var existe = await contexto.Set<LoginExterno>().AsNoTracking()
            .Where(l => l.Id == id && l.UtilizadorId == utilizadorId && l.RemovidoEm == null)
            .Select(l => l.Fornecedor)
            .FirstOrDefaultAsync(ct);
        if (existe is null || !activos.Contains(existe))
        {
            return Recusar(StatusCodes.Status404NotFound, MensagemInexistente);
        }

        Utilizador? relido = null;
        string fornecedor = existe;
        var recusa = await contexto.Database.CreateExecutionStrategy().ExecuteAsync<IResult?>(async ct =>
        {
            contexto.ChangeTracker.Clear();
            await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
            try
            {
                var utilizador = await GestorFormasEntrada.BloquearParaRetirarAsync(contexto, utilizadorId, opcoes.ChavesAcesso is not null, activos, ct);
                var login = await contexto.Set<LoginExterno>().AsTracking()
                    .FirstOrDefaultAsync(l => l.Id == id && l.UtilizadorId == utilizadorId && l.RemovidoEm == null, ct);
                if (login is null)
                {
                    return Recusar(StatusCodes.Status404NotFound, MensagemInexistente);
                }

                fornecedor = login.Fornecedor;
                // O login e o carimbo gravam-se juntos, no UpdateAsync do store.
                var resultado = await utilizadores.RemoveLoginAsync(utilizador, login.Fornecedor, Encoding.UTF8.GetString(login.ChaveFornecedor));
                if (!resultado.Succeeded)
                {
                    return resultado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure))
                        ? Recusar(StatusCodes.Status409Conflict, EuEndpoints.MensagemConflito)
                        : Recusar(StatusCodes.Status400BadRequest, string.Join(' ', resultado.Errors.Select(e => e.Description)));
                }

                await transaccao.CommitAsync(ct);
                relido = utilizador;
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

        fila.Avisar(relido!, e => ModelosEmail.FormaEntradaRemovida(e, relido!.Nome, fornecedor));
        return await EuEndpoints.EntrarComTokensAsync(sessoes, relido!, quem);
    }

    private static Task<bool> ActivoAsync(SiGestaoDbContext contexto, IdentidadeExterna identidade, CancellationToken ct) =>
        LoginExterno.ProcurarPorChave(contexto.Set<LoginExterno>().AsNoTracking(), identidade.Fornecedor, identidade.Chave).AnyAsync(l => l.RemovidoEm == null, ct);

    private static ProblemHttpResult Recusar(int estado, string detalhe) => TypedResults.Problem(detalhe, statusCode: estado);
}
