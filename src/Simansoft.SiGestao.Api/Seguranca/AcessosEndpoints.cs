using System.Security.Claims;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Endpoints dos acessos à empresa actual e da redefinição da palavra-passe de quem tem acesso.</summary>
internal static class AcessosEndpoints
{
    private const string Rota = "/seguranca/acessos";
    private const string Etiqueta = "Segurança — Acessos";
    private const string MensagemNaoExiste = "O acesso não existe.";
    private const string MensagemVersao = "O acesso foi alterado entretanto; leia-o de novo.";
    private const string MensagemEmail = "Não existe um utilizador com este email.";

    public static void MapAcessos(this RouteGroupBuilder v1)
    {
        var grupo = v1.MapGroup(Rota).ExigePermissao(PermissoesBase.AcessosGerir.Codigo).WithTags(Etiqueta);
        grupo.MapGet(string.Empty, ListarAsync)
            .WithSummary("Listar os acessos")
            .WithDescription("Devolve os acessos da empresa, por nome do utilizador, com o perfil de cada um.")
            .Produces<IReadOnlyList<RespostaAcesso>>(StatusCodes.Status200OK);
        grupo.MapPost(string.Empty, DarAsync)
            .WithSummary("Dar acesso")
            .WithDescription("Dá a um utilizador, pelo email, acesso à empresa com um perfil que caiba nas permissões do autor.")
            .Produces<RespostaAcesso>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        grupo.MapPut("/{id:guid}", MudarAsync)
            .WithSummary("Mudar o perfil de um acesso")
            .WithDescription("Muda o perfil do acesso; a versão tem de ser a lida e o perfil, antes e depois, tem de caber nas permissões do autor.")
            .Produces<RespostaAcesso>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        grupo.MapDelete("/{id:guid}", RetirarAsync)
            .WithSummary("Retirar um acesso")
            .WithDescription("Retira o acesso, se o perfil couber nas permissões do autor e não for o do último Administrador.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        v1.MapGroup(Rota).ExigePermissao(PermissoesBase.UtilizadoresRedefinirPalavraPasse.Codigo).WithTags(Etiqueta)
            .MapPut("/{id:guid}/palavra-passe", RedefinirPalavraPasseAsync)
            .WithSummary("Redefinir a palavra-passe")
            .WithDescription("Define uma palavra-passe temporária, desbloqueia a conta e termina as sessões, se o perfil do utilizador couber nas permissões do autor em todas as empresas dele.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static IQueryable<RespostaAcesso> Consulta(SiGestaoDbContext contexto, Guid? acessoId = null) =>
        from a in contexto.Set<Acesso>().AsNoTracking()
        where acessoId == null || a.Id == acessoId
        join u in contexto.Set<Utilizador>() on a.UtilizadorId equals u.Id
        join p in contexto.Set<Perfil>() on a.PerfilId equals p.Id
        orderby u.Nome, a.Id
        select new RespostaAcesso(a.Id, u.Id, u.Nome, u.Email, p.Id, p.Nome, p.Administrador, a.Versao);

    private static async Task<IResult> ListarAsync(SiGestaoDbContext contexto, CancellationToken ct)
    {
        IReadOnlyList<RespostaAcesso> acessos = await Consulta(contexto).ToListAsync(ct);
        return TypedResults.Ok(acessos);
    }

    private static async Task<IResult> DarAsync(PedidoDarAcesso pedido, ClaimsPrincipal quem, SiGestaoDbContext contexto, UserManager<Utilizador> utilizadores, CancellationToken ct)
    {
        if (pedido.Email is null)
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique o email e o perfil.");
        }

        var utilizadorId = AutenticacaoEndpoints.PodePesquisar(utilizadores, pedido.Email)
            ? await ProcurarAsync(contexto, utilizadores.NormalizeEmail(pedido.Email), ct)
            : null;
        if (utilizadorId is null)
        {
            return Recusar(StatusCodes.Status404NotFound, MensagemEmail);
        }

        var autorId = Autor(quem, utilizadores);
        return await EscreverAsync(contexto, MensagemVersao, async ct =>
        {
            var acesso = await GestorAcessos.DarAcessoAsync(contexto, autorId, utilizadorId.Value, pedido.PerfilId, ct);
            return TypedResults.Created((string?)null, await Consulta(contexto, acesso.Id).SingleAsync(ct));
        }, ct);
    }

    private static async Task<IResult> MudarAsync(Guid id, PedidoMudarAcesso pedido, ClaimsPrincipal quem, SiGestaoDbContext contexto, UserManager<Utilizador> utilizadores, CancellationToken ct)
    {
        var autorId = Autor(quem, utilizadores);
        return await EscreverAsync(contexto, MensagemVersao, async ct =>
        {
            var acesso = await GestorAcessos.MudarAcessoAsync(contexto, autorId, id, pedido.Versao, pedido.PerfilId, ct);
            return TypedResults.Ok(await Consulta(contexto, acesso.Id).SingleAsync(ct));
        }, ct);
    }

    private static async Task<IResult> RetirarAsync(Guid id, ClaimsPrincipal quem, SiGestaoDbContext contexto, UserManager<Utilizador> utilizadores, CancellationToken ct)
    {
        var autorId = Autor(quem, utilizadores);
        return await EscreverAsync(contexto, MensagemVersao, async ct =>
        {
            await GestorAcessos.RetirarAcessoAsync(contexto, autorId, id, ct);
            return TypedResults.NoContent();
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

        var alvoId = await contexto.Set<Acesso>().AsNoTracking().Where(a => a.Id == id).Select(a => (Guid?)a.UtilizadorId).FirstOrDefaultAsync(ct);
        if (alvoId is null)
        {
            return Recusar(StatusCodes.Status404NotFound, MensagemNaoExiste);
        }

        var autorId = Autor(quem, utilizadores);
        if (alvoId == autorId)
        {
            return Recusar(StatusCodes.Status403Forbidden, "Para mudar a sua palavra-passe use POST /v1/seguranca/eu/palavra-passe.");
        }

        var alvos = await LerAcessosAsync(contexto, alvoId.Value, ct);
        var autor = await LerAcessosAsync(contexto, autorId, ct);
        var utilizador = await utilizadores.FindByIdAsync(alvoId.Value.ToString());
        if (utilizador is null)
        {
            return Recusar(StatusCodes.Status404NotFound, MensagemNaoExiste);
        }

        if (utilizador.AdministradorInstalacao
            || alvos.Any(a => !autor.TryGetValue(a.Key, out var meu)
                || !(meu.Administrador || meu.Codigos.Contains(PermissoesBase.UtilizadoresRedefinirPalavraPasse.Codigo))
                || !GestorAcessos.Cabe(a.Value, meu)))
        {
            return Recusar(StatusCodes.Status403Forbidden, "Não pode redefinir a palavra-passe deste utilizador.");
        }

        return (IResult?)await UtilizadoresEndpoints.RedefinirAsync(utilizador, pedido.PalavraPasse, utilizadores, loja, fila, (await utilizadores.GetUserAsync(quem))?.Nome ?? string.Empty, ct) ?? TypedResults.NoContent();
    }

    // Todas as empresas do utilizador, sem o filtro da empresa actual: o perfil de cada uma, com as permissões.
    private static async Task<Dictionary<Guid, (bool Administrador, HashSet<string> Codigos)>> LerAcessosAsync(SiGestaoDbContext contexto, Guid utilizadorId, CancellationToken ct)
    {
        var filtro = new[] { ModeloExtensions.FiltroEmpresa };
        var linhas = await (
            from a in contexto.Set<Acesso>().IgnoreQueryFilters(filtro).AsNoTracking()
            where a.UtilizadorId == utilizadorId
            join p in contexto.Set<Perfil>().IgnoreQueryFilters(filtro) on new { a.EmpresaId, a.PerfilId } equals new { p.EmpresaId, PerfilId = p.Id }
            join pp in contexto.Set<PerfilPermissao>().IgnoreQueryFilters(filtro) on new { p.EmpresaId, PerfilId = p.Id } equals new { pp.EmpresaId, pp.PerfilId } into permissoes
            from pp in permissoes.DefaultIfEmpty()
            select new { a.EmpresaId, p.Administrador, Permissao = pp == null ? null : pp.Permissao }).ToListAsync(ct);
        return linhas.GroupBy(l => l.EmpresaId).ToDictionary(
            g => g.Key,
            g => (g.First().Administrador, new HashSet<string>(g.Where(l => l.Permissao is not null).Select(l => l.Permissao!), StringComparer.Ordinal)));
    }

    private static Task<Guid?> ProcurarAsync(SiGestaoDbContext contexto, string? emailNormalizado, CancellationToken ct) =>
        contexto.Set<Utilizador>().AsNoTracking().Where(u => u.EmailNormalizado == emailNormalizado).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct);

    internal static Guid Autor(ClaimsPrincipal quem, UserManager<Utilizador> utilizadores) =>
        Guid.TryParse(utilizadores.GetUserId(quem), out var id) ? id : Guid.Empty;

    // Estratégia, transacção, operação e commit; os catch só traduzem as recusas do GestorAcessos, o resto sobe (500).
    internal static Task<IResult> EscreverAsync(SiGestaoDbContext contexto, string mensagemVersao, Func<CancellationToken, Task<IResult>> operacao, CancellationToken ct) =>
        contexto.Database.CreateExecutionStrategy().ExecuteAsync(async ct =>
        {
            await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
            try
            {
                var resultado = await operacao(ct);
                await transaccao.CommitAsync(ct);
                return resultado;
            }
            catch (ArgumentException e) when (e.ParamName == "perfilId")
            {
                return Recusar(StatusCodes.Status404NotFound, "O perfil não existe.");
            }
            catch (ArgumentException e) when (e.ParamName == "acessoId")
            {
                return Recusar(StatusCodes.Status404NotFound, MensagemNaoExiste);
            }
            catch (ArgumentException e) when (e.ParamName == "utilizadorId")
            {
                return Recusar(StatusCodes.Status404NotFound, MensagemEmail);
            }
            catch (UnauthorizedAccessException e) when (e.Message == GestorAcessos.MensagemNaoCabe)
            {
                return Recusar(StatusCodes.Status403Forbidden, "O perfil não cabe nas suas permissões.");
            }
            catch (UnauthorizedAccessException e) when (e.Message == GestorAcessos.MensagemSemAcesso)
            {
                return Recusar(StatusCodes.Status403Forbidden, "Não tem acesso a esta empresa.");
            }
            catch (InvalidOperationException e) when (e.Message == GestorAcessos.MensagemJaTemAcesso)
            {
                return Recusar(StatusCodes.Status409Conflict, "O utilizador já tem acesso a esta empresa.");
            }
            catch (InvalidOperationException e) when (e.Message == GestorAcessos.MensagemUltimoAdministrador)
            {
                return Recusar(StatusCodes.Status409Conflict, e.Message);
            }
            catch (InvalidOperationException e) when (e.Message == GestorAcessos.MensagemPerfilAdministrador)
            {
                return Recusar(StatusCodes.Status409Conflict, "O perfil Administrador não se altera nem se apaga.");
            }
            catch (InvalidOperationException e) when (e.Message == GestorAcessos.MensagemPerfilComAcessos)
            {
                return Recusar(StatusCodes.Status409Conflict, PerfisEndpoints.MensagemEmUso);
            }
            catch (InvalidOperationException e) when (e.Message == GestorAcessos.MensagemPerfilComConvites)
            {
                return Recusar(StatusCodes.Status409Conflict, "O perfil tem convites pendentes: cancele-os antes de o apagar.");
            }
            catch (DbUpdateConcurrencyException)
            {
                return Recusar(StatusCodes.Status409Conflict, mensagemVersao);
            }
        }, ct);

    private static ProblemHttpResult Recusar(int estado, string detalhe) => TypedResults.Problem(detalhe, statusCode: estado);
}
