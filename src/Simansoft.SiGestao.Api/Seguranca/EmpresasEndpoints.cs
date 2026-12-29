using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Endpoints das empresas da instalação, só para o administrador da instalação.</summary>
internal static class EmpresasEndpoints
{
    private const string MensagemVersao = "A empresa foi alterada entretanto; leia-a de novo.";

    public static void MapEmpresas(this RouteGroupBuilder v1)
    {
        var grupo = v1.MapGroup("/seguranca/empresas").ExigeAdministradorInstalacao().WithTags("Segurança — Empresas");
        grupo.MapGet(string.Empty, ListarAsync)
            .WithSummary("Listar as empresas")
            .WithDescription("Devolve todas as empresas da instalação, por nome.")
            .Produces<IReadOnlyList<RespostaEmpresa>>(StatusCodes.Status200OK);
        grupo.MapPost(string.Empty, CriarAsync)
            .WithSummary("Criar uma empresa")
            .WithDescription("Cria a empresa, o seu perfil Administrador e o acesso do utilizador indicado, numa só transacção.")
            .Produces<RespostaEmpresa>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        var actual = v1.MapGroup("/seguranca/empresas/actual").ExigeEmpresa().WithTags("Segurança — Empresas");
        actual.MapGet(string.Empty, LerActualAsync)
            .WithSummary("Ver a empresa actual")
            .WithDescription("Devolve a empresa do cabeçalho X-Empresa.")
            .Produces<RespostaEmpresa>(StatusCodes.Status200OK);
        actual.MapPut(string.Empty, AlterarActualAsync)
            .ExigePermissao(PermissoesBase.EmpresaAlterar.Codigo)
            .WithSummary("Alterar a empresa actual")
            .WithDescription("Altera o nome e o fuso da empresa; a versão tem de ser a lida.")
            .Produces<RespostaEmpresa>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<IResult> LerActualAsync([FromServices] EmpresaActual actual, SiGestaoDbContext contexto, CancellationToken ct) =>
        TypedResults.Ok(Resposta(await contexto.Set<Empresa>().AsNoTracking().SingleAsync(e => e.Id == actual.Id, ct)));

    private static async Task<IResult> AlterarActualAsync(PedidoAlterarEmpresa pedido, [FromServices] EmpresaActual actual, SiGestaoDbContext contexto, CancellationToken ct)
    {
        if (pedido.Nome is null || pedido.Fuso is null)
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique o nome e o fuso.");
        }

        var empresa = await contexto.Set<Empresa>().AsTracking().SingleAsync(e => e.Id == actual.Id, ct);
        if (empresa.Versao != pedido.Versao)
        {
            return Recusar(StatusCodes.Status409Conflict, MensagemVersao);
        }

        try
        {
            empresa.Nome = pedido.Nome;
            empresa.Fuso = pedido.Fuso;
        }
        catch (ArgumentException e) when (e.ParamName is "nome" or "fuso")
        {
            return Recusar(StatusCodes.Status400BadRequest, Recusa.Mensagem(e));
        }

        try
        {
            await contexto.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Recusar(StatusCodes.Status409Conflict, MensagemVersao);
        }

        return TypedResults.Ok(Resposta(empresa));
    }

    private static RespostaEmpresa Resposta(Empresa e) => new(e.Id, e.Nome, e.Pais, e.NumeroFiscal, e.Fuso, e.Versao);

    private static async Task<IResult> ListarAsync(SiGestaoDbContext contexto, CancellationToken ct)
    {
        IReadOnlyList<RespostaEmpresa> empresas = await contexto.Set<Empresa>().AsNoTracking()
            .OrderBy(e => e.Nome).ThenBy(e => e.Id)
            .Select(e => new RespostaEmpresa(e.Id, e.Nome, e.Pais, e.NumeroFiscal, e.Fuso, e.Versao))
            .ToListAsync(ct);
        return TypedResults.Ok(empresas);
    }

    private static async Task<IResult> CriarAsync(PedidoCriarEmpresa pedido, SiGestaoDbContext contexto, IServiceScopeFactory ambitos, [FromServices] ContextoAuditoria auditoria, CancellationToken ct)
    {
        if (pedido.Nome is null || pedido.Pais is null || pedido.NumeroFiscal is null || pedido.Fuso is null)
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique o nome, o país, o número fiscal e o fuso.");
        }

        return await CriarEmpresaAsync(contexto, ambitos, auditoria, pedido.Nome, pedido.Pais, pedido.NumeroFiscal, pedido.Fuso, (_, _) => Task.FromResult<(Guid, IResult?)>((pedido.AdministradorId, null)), null, ct);
    }

    /// <summary>Cria a empresa, o perfil Administrador e o acesso numa só transacção. O <paramref name="administrador"/> corre no âmbito sem empresa, depois de gravada a empresa, e dá o administrador (ou recusa).
    /// Se a gravação ou o <paramref name="administrador"/> rebentar num índice único, <paramref name="outraCorrida"/> (depois do rollback) dá a resposta da corrida (ou nulo, e a falha relança-se).</summary>
    internal static async Task<IResult> CriarEmpresaAsync(
        SiGestaoDbContext contexto,
        IServiceScopeFactory ambitos,
        ContextoAuditoria auditoria,
        string nome,
        string pais,
        string numeroFiscal,
        string fuso,
        Func<IServiceProvider, CancellationToken, Task<(Guid AdministradorId, IResult? Recusa)>> administrador,
        Func<SiGestaoDbContext, CancellationToken, Task<IResult?>>? outraCorrida,
        CancellationToken ct) =>
        await contexto.Database.CreateExecutionStrategy().ExecuteAsync<IResult>(async ct =>
        {
            Empresa empresa;
            try
            {
                empresa = new Empresa(nome, pais, numeroFiscal, fuso);
            }
            catch (ArgumentException e)
            {
                return Recusar(StatusCodes.Status400BadRequest, Recusa.Mensagem(e));
            }

            // Âmbito A: contexto sem empresa activa (mesmo com X-Empresa no pedido), para gravar a empresa.
            await using var ambitoA = ambitos.CreateAsyncScope();
            ambitoA.ServiceProvider.GetRequiredService<ContextoAuditoria>().CopiarDe(auditoria);
            var contextoA = ambitoA.ServiceProvider.GetRequiredService<SiGestaoDbContext>();
            await using var transaccao = await contextoA.Database.BeginTransactionAsync(ct);
            if (await Existe(contextoA, empresa, ct))
            {
                return Repetida();
            }

            Guid administradorId;
            try
            {
                contextoA.Add(empresa);
                await contextoA.SaveChangesAsync(ct);
                var (id, recusa) = await administrador(ambitoA.ServiceProvider, ct);
                if (recusa is not null)
                {
                    return recusa;
                }

                administradorId = id;
            }
            catch (DbUpdateException e) when (e is not DbUpdateConcurrencyException)
            {
                // No PostgreSQL a transacção fica abortada: desfaz-se antes de reler.
                await transaccao.RollbackAsync(ct);
                contextoA.ChangeTracker.Clear();
                if (await Existe(contextoA, empresa, ct))
                {
                    return Repetida();
                }

                if (outraCorrida is not null && await outraCorrida(contextoA, ct) is { } resposta)
                {
                    return resposta;
                }

                throw;
            }

            // Âmbito B: contexto da empresa nova, na mesma ligação e transacção (como o Semeador).
            await using var ambitoB = ambitos.CreateAsyncScope();
            ambitoB.ServiceProvider.GetRequiredService<ContextoAuditoria>().CopiarDe(auditoria);
            ambitoB.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresa.Id);
            var contextoB = ambitoB.ServiceProvider.GetRequiredService<SiGestaoDbContext>();
            contextoB.Database.SetDbConnection(contextoA.Database.GetDbConnection());
            await contextoB.Database.UseTransactionAsync(transaccao.GetDbTransaction(), ct);
            try
            {
                await GestorAcessos.CriarPerfilAdministradorAsync(contextoB, administradorId, ct);
            }
            catch (ArgumentException e) when (e.ParamName == "utilizadorId")
            {
                return Recusar(StatusCodes.Status404NotFound, "O utilizador não existe.");
            }

            await transaccao.CommitAsync(ct);
            return TypedResults.Created((string?)null, new RespostaEmpresa(empresa.Id, empresa.Nome, empresa.Pais, empresa.NumeroFiscal, empresa.Fuso, empresa.Versao));
        }, ct);

    private static Task<bool> Existe(SiGestaoDbContext contexto, Empresa empresa, CancellationToken ct) =>
        contexto.Set<Empresa>().AsNoTracking().AnyAsync(e => e.Pais == empresa.Pais && e.NumeroFiscal == empresa.NumeroFiscal, ct);

    private static ProblemHttpResult Repetida() => Recusar(StatusCodes.Status409Conflict, "Já existe uma empresa com este número fiscal neste país.");

    private static ProblemHttpResult Recusar(int estado, string detalhe) => TypedResults.Problem(detalhe, statusCode: estado);
}
