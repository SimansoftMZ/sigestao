using System.Security.Claims;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Endpoints dos convites à empresa actual.</summary>
internal static class ConvitesEndpoints
{
    /// <summary>Propósito do token do link do convite; a fase de aceitação valida-o com o mesmo.</summary>
    internal const string PropositoToken = "Simansoft.SiGestao.Convite";

    private const string Rota = "/seguranca/convites";
    private const string MensagemVersao = "O convite foi alterado entretanto; leia-o de novo.";
    private const string MensagemNaoExiste = "O convite não existe.";

    public static void MapConvites(this RouteGroupBuilder v1)
    {
        var grupo = v1.MapGroup(Rota).ExigePermissao(PermissoesBase.AcessosGerir.Codigo).WithTags("Segurança — Convites");
        grupo.MapPost(string.Empty, ConvidarAsync)
            .WithSummary("Convidar")
            .WithDescription("Convida um email para a empresa com um perfil que caiba nas permissões do autor e envia o link por email; se a conta já tem o email confirmado, dá logo o acesso e avisa-a.")
            .Produces<RespostaConvite>(StatusCodes.Status201Created)
            .Produces<RespostaAcesso>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ExigeEnvioEmail();
        grupo.MapGet(string.Empty, ListarAsync)
            .WithSummary("Listar os convites")
            .WithDescription("Devolve os convites da empresa, os que expiram mais tarde primeiro, com o estado calculado.")
            .Produces<IReadOnlyList<RespostaConvite>>(StatusCodes.Status200OK);
        grupo.MapDelete("/{id:guid}", CancelarAsync)
            .WithSummary("Cancelar um convite")
            .WithDescription("Cancela um convite pendente, expirado ou não, se o perfil couber nas permissões do autor.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        grupo.MapPost("/{id:guid}/reenviar", ReenviarAsync)
            .WithSummary("Reenviar um convite")
            .WithDescription("Renova a validade de um convite pendente e envia o link de novo por email.")
            .Produces<RespostaConvite>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ExigeEnvioEmail();
    }

    private static async Task<IResult> ConvidarAsync(
        PedidoConvidar pedido,
        ClaimsPrincipal quem,
        SiGestaoDbContext contexto,
        UserManager<Utilizador> utilizadores,
        EmpresaActual empresa,
        LimitesPedidos limites,
        FilaEmail fila,
        OpcoesEmail opcoes,
        IDataProtectionProvider protecao,
        TimeProvider relogio,
        HttpContext http,
        CancellationToken ct)
    {
        if (pedido.Email is null)
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique o email e o perfil.");
        }

        string normalizado;
        try
        {
            normalizado = Utilizador.NormalizarEmail(pedido.Email);
        }
        catch (ArgumentException e)
        {
            return Recusar(StatusCodes.Status400BadRequest, Recusa.Mensagem(e));
        }

        // Antes da operação, também quando ela acaba em recusa.
        var podeEnviar = limites.TentarEnvioAutenticado($"{empresa.Id:N}:{normalizado}", out var esperar);
        var autorId = AcessosEndpoints.Autor(quem, utilizadores);
        RespostaConvite? convite = null;
        RespostaAcesso? acesso = null;
        var resultado = await AcessosEndpoints.EscreverSemCorridaAsync(
            contexto,
            MensagemVersao,
            async ct =>
            {
                convite = null;
                acesso = null;
                var (novo, dado) = await GestorConvites.ConvidarAsync(contexto, autorId, pedido.Email, pedido.PerfilId, relogio, ct);
                if (novo is not null)
                {
                    if (!podeEnviar)
                    {
                        return LimitesPedidos.Recusar(http, esperar);
                    }

                    convite = (await Consulta(contexto, relogio, novo.Id).SingleAsync(ct));
                    return TypedResults.Created((string?)null, convite);
                }

                acesso = await AcessosEndpoints.Consulta(contexto, dado!.Id).SingleAsync(ct);
                return TypedResults.Ok(acesso);
            },
            ct2 => contexto.Set<Acesso>().AsNoTracking().AnyAsync(a => contexto.Set<Utilizador>().Any(u => u.Id == a.UtilizadorId && u.EmailNormalizado == normalizado), ct2),
            ct);
        if (resultado is IStatusCodeHttpResult { StatusCode: < 400 })
        {
            // Fora da estratégia: uma repetição nunca duplica emails.
            if (convite is not null)
            {
                await EnfileirarAsync(contexto, empresa, fila, opcoes, protecao, convite, ct);
            }
            else if (acesso is not null)
            {
                await AcessosEndpoints.AvisarAcessoAsync(contexto, fila, empresa, podeEnviar, acesso, ct);
            }
        }

        return resultado;
    }

    private static async Task<IResult> ListarAsync(SiGestaoDbContext contexto, TimeProvider relogio, CancellationToken ct)
    {
        IReadOnlyList<RespostaConvite> convites = await Consulta(contexto, relogio, null).ToListAsync(ct);
        return TypedResults.Ok(convites);
    }

    private static async Task<IResult> CancelarAsync(Guid id, ClaimsPrincipal quem, SiGestaoDbContext contexto, UserManager<Utilizador> utilizadores, CancellationToken ct)
    {
        var autorId = AcessosEndpoints.Autor(quem, utilizadores);
        return await AcessosEndpoints.EscreverAsync(contexto, MensagemVersao, async ct =>
        {
            await GestorConvites.CancelarAsync(contexto, autorId, id, ct);
            return TypedResults.NoContent();
        }, ct);
    }

    private static async Task<IResult> ReenviarAsync(
        Guid id,
        ClaimsPrincipal quem,
        SiGestaoDbContext contexto,
        UserManager<Utilizador> utilizadores,
        EmpresaActual empresa,
        LimitesPedidos limites,
        FilaEmail fila,
        OpcoesEmail opcoes,
        IDataProtectionProvider protecao,
        TimeProvider relogio,
        HttpContext http,
        CancellationToken ct)
    {
        var normalizado = await contexto.Set<Convite>().AsNoTracking().Where(c => c.Id == id).Select(c => c.EmailNormalizado).FirstOrDefaultAsync(ct);
        if (normalizado is null)
        {
            return Recusar(StatusCodes.Status404NotFound, MensagemNaoExiste);
        }

        if (!limites.TentarEnvioAutenticado($"{empresa.Id:N}:{normalizado}", out var esperar))
        {
            return LimitesPedidos.Recusar(http, esperar);
        }

        var autorId = AcessosEndpoints.Autor(quem, utilizadores);
        RespostaConvite? convite = null;
        var resultado = await AcessosEndpoints.EscreverAsync(contexto, MensagemVersao, async ct =>
        {
            convite = null;
            await GestorConvites.ReenviarAsync(contexto, autorId, id, relogio, ct);
            convite = await Consulta(contexto, relogio, id).SingleAsync(ct);
            return TypedResults.Ok(convite);
        }, ct);
        if (convite is not null && resultado is IStatusCodeHttpResult { StatusCode: < 400 })
        {
            await EnfileirarAsync(contexto, empresa, fila, opcoes, protecao, convite, ct);
        }

        return resultado;
    }

    private static async Task EnfileirarAsync(SiGestaoDbContext contexto, EmpresaActual empresa, FilaEmail fila, OpcoesEmail opcoes, IDataProtectionProvider protecao, RespostaConvite convite, CancellationToken ct)
    {
        var nomeEmpresa = await contexto.Set<Empresa>().AsNoTracking().Where(e => e.Id == empresa.Id).Select(e => e.Nome).SingleAsync(ct);
        var token = protecao.CreateProtector(PropositoToken).ToTimeLimitedDataProtector().Protect(convite.Id.ToString("N"), new DateTimeOffset(DateTime.SpecifyKind(convite.ExpiraEm, DateTimeKind.Utc)));
        var link = ModelosEmail.Link(opcoes, "/convites/aceitar", ("token", token));
        fila.Enfileirar(ModelosEmail.Convite(convite.Email, nomeEmpresa, convite.Perfil ?? string.Empty, convite.ConvidadoPor, link));
    }

    private static IQueryable<RespostaConvite> Consulta(SiGestaoDbContext contexto, TimeProvider relogio, Guid? id)
    {
        var agora = relogio.GetUtcNow().UtcDateTime;
        return from c in contexto.Set<Convite>().AsNoTracking()
               where id == null || c.Id == id
               join p in contexto.Set<Perfil>() on c.PerfilId equals (Guid?)p.Id into perfis
               from p in perfis.DefaultIfEmpty()
               join u in contexto.Set<Utilizador>() on c.ConvidadoPorId equals u.Id
               orderby c.ExpiraEm descending, c.Id
               select new RespostaConvite(
                   c.Id,
                   c.Email,
                   c.PerfilId,
                   p == null ? null : p.Nome,
                   c.Estado == EstadoConvite.Pendente ? (agora >= c.ExpiraEm ? "Expirado" : "Pendente") : (c.Estado == EstadoConvite.Aceite ? "Aceite" : "Cancelado"),
                   c.ExpiraEm,
                   c.ConvidadoPorId,
                   u.Nome,
                   c.Versao);
    }

    private static ProblemHttpResult Recusar(int estado, string detalhe) => TypedResults.Problem(detalhe, statusCode: estado);
}
