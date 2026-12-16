using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Endpoints das empresas da instalação, só para o administrador da instalação.</summary>
internal static class EmpresasEndpoints
{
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
    }

    private static async Task<IResult> ListarAsync(SiGestaoDbContext contexto, CancellationToken ct)
    {
        IReadOnlyList<RespostaEmpresa> empresas = await contexto.Set<Empresa>().AsNoTracking()
            .OrderBy(e => e.Nome).ThenBy(e => e.Id)
            .Select(e => new RespostaEmpresa(e.Id, e.Nome, e.Pais, e.NumeroFiscal, e.Fuso, e.Versao))
            .ToListAsync(ct);
        return TypedResults.Ok(empresas);
    }

    private static async Task<IResult> CriarAsync(PedidoCriarEmpresa pedido, SiGestaoDbContext contexto, IServiceScopeFactory ambitos, CancellationToken ct)
    {
        if (pedido.Nome is null || pedido.Pais is null || pedido.NumeroFiscal is null || pedido.Fuso is null)
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique o nome, o país, o número fiscal e o fuso.");
        }

        return await contexto.Database.CreateExecutionStrategy().ExecuteAsync<IResult>(async ct =>
        {
            Empresa empresa;
            try
            {
                empresa = new Empresa(pedido.Nome, pedido.Pais, pedido.NumeroFiscal, pedido.Fuso);
            }
            catch (ArgumentException e)
            {
                return Recusar(StatusCodes.Status400BadRequest, Recusa.Mensagem(e));
            }

            // Âmbito A: contexto sem empresa activa (mesmo com X-Empresa no pedido), para gravar a empresa.
            await using var ambitoA = ambitos.CreateAsyncScope();
            var contextoA = ambitoA.ServiceProvider.GetRequiredService<SiGestaoDbContext>();
            await using var transaccao = await contextoA.Database.BeginTransactionAsync(ct);
            if (await Existe(contextoA, empresa, ct))
            {
                return Repetida();
            }

            contextoA.Add(empresa);
            try
            {
                await contextoA.SaveChangesAsync(ct);
            }
            catch (DbUpdateException e) when (e is not DbUpdateConcurrencyException)
            {
                // No PostgreSQL a transacção fica abortada: desfaz-se antes de reler.
                await transaccao.RollbackAsync(ct);
                contextoA.Entry(empresa).State = EntityState.Detached;
                if (await Existe(contextoA, empresa, ct))
                {
                    return Repetida();
                }

                throw;
            }

            // Âmbito B: contexto da empresa nova, na mesma ligação e transacção (como o Semeador).
            await using var ambitoB = ambitos.CreateAsyncScope();
            ambitoB.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresa.Id);
            var contextoB = ambitoB.ServiceProvider.GetRequiredService<SiGestaoDbContext>();
            contextoB.Database.SetDbConnection(contextoA.Database.GetDbConnection());
            await contextoB.Database.UseTransactionAsync(transaccao.GetDbTransaction(), ct);
            try
            {
                await GestorAcessos.CriarPerfilAdministradorAsync(contextoB, pedido.AdministradorId, ct);
            }
            catch (ArgumentException e) when (e.ParamName == "utilizadorId")
            {
                return Recusar(StatusCodes.Status404NotFound, "O utilizador não existe.");
            }

            await transaccao.CommitAsync(ct);
            return TypedResults.Created((string?)null, new RespostaEmpresa(empresa.Id, empresa.Nome, empresa.Pais, empresa.NumeroFiscal, empresa.Fuso, empresa.Versao));
        }, ct);
    }

    private static Task<bool> Existe(SiGestaoDbContext contexto, Empresa empresa, CancellationToken ct) =>
        contexto.Set<Empresa>().AsNoTracking().AnyAsync(e => e.Pais == empresa.Pais && e.NumeroFiscal == empresa.NumeroFiscal, ct);

    private static ProblemHttpResult Repetida() => Recusar(StatusCodes.Status409Conflict, "Já existe uma empresa com este número fiscal neste país.");

    private static ProblemHttpResult Recusar(int estado, string detalhe) => TypedResults.Problem(detalhe, statusCode: estado);
}
