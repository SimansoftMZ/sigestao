using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Endpoints do catálogo de permissões e dos perfis da empresa actual.</summary>
internal static class PerfisEndpoints
{
    private const string MensagemCorpo = "Indique o nome e as permissões.";
    private const string MensagemNaoCabe = "O perfil não cabe nas suas permissões.";
    private const string MensagemNomeRepetido = "Já existe um perfil com este nome nesta empresa.";
    private const string MensagemVersao = "O perfil foi alterado entretanto; leia-o de novo.";
    private const string MensagemEmUso = "O perfil está em uso: mude ou retire os acessos que o usam antes de o apagar.";

    public static void MapPerfis(this RouteGroupBuilder v1)
    {
        v1.MapGroup("/seguranca/permissoes").ExigeEmpresa().WithTags("Segurança — Permissões")
            .MapGet(string.Empty, ListarPermissoes)
            .WithSummary("Listar as permissões")
            .WithDescription("Devolve o catálogo de permissões, pela ordem do catálogo.")
            .Produces<IReadOnlyList<RespostaPermissao>>(StatusCodes.Status200OK);

        var grupo = v1.MapGroup("/seguranca/perfis").ExigePermissao(PermissoesBase.PerfisGerir.Codigo).WithTags("Segurança — Perfis");
        grupo.MapGet(string.Empty, ListarAsync)
            .WithSummary("Listar os perfis")
            .WithDescription("Devolve os perfis da empresa, por nome, com as suas permissões; o Administrador traz todo o catálogo.")
            .Produces<IReadOnlyList<RespostaPerfil>>(StatusCodes.Status200OK);
        grupo.MapPost(string.Empty, CriarAsync)
            .WithSummary("Criar um perfil")
            .WithDescription("Cria um perfil; as permissões têm de caber nas do autor.")
            .Produces<RespostaPerfil>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict);
        grupo.MapPut("/{id:guid}", AlterarAsync)
            .WithSummary("Alterar um perfil")
            .WithDescription("Altera o nome e as permissões; a versão tem de ser a lida e o perfil, antes e depois, tem de caber nas permissões do autor.")
            .Produces<RespostaPerfil>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        grupo.MapDelete("/{id:guid}", ApagarAsync)
            .WithSummary("Apagar um perfil")
            .WithDescription("Apaga o perfil e as suas permissões, se não tiver acessos e couber nas permissões do autor.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static Ok<IReadOnlyList<RespostaPermissao>> ListarPermissoes(CatalogoPermissoes catalogo)
    {
        IReadOnlyList<RespostaPermissao> permissoes = [.. catalogo.Todas.Select(p => new RespostaPermissao(p.Codigo, p.Descricao))];
        return TypedResults.Ok(permissoes);
    }

    private static async Task<IResult> ListarAsync(SiGestaoDbContext contexto, CatalogoPermissoes catalogo, CancellationToken ct)
    {
        var perfis = await contexto.Set<Perfil>().AsNoTracking()
            .OrderBy(p => p.Nome).ThenBy(p => p.Id)
            .Select(p => new { p.Id, p.Nome, p.Administrador, p.Versao, Permissoes = p.Permissoes.Select(l => l.Permissao).ToList() })
            .ToListAsync(ct);
        IReadOnlyList<RespostaPerfil> resposta =
        [
            .. perfis.Select(p => new RespostaPerfil(
                p.Id,
                p.Nome,
                p.Administrador,
                p.Administrador ? [.. catalogo.Todas.Select(c => c.Codigo)] : [.. p.Permissoes.Order(StringComparer.Ordinal)],
                p.Versao)),
        ];
        return TypedResults.Ok(resposta);
    }

    private static async Task<IResult> CriarAsync(PedidoCriarPerfil pedido, SiGestaoDbContext contexto, CatalogoPermissoes catalogo, AcessoActual acesso, CancellationToken ct)
    {
        if (pedido.Nome is null || pedido.Permissoes is null)
        {
            return Recusar(StatusCodes.Status400BadRequest, MensagemCorpo);
        }

        Perfil perfil;
        try
        {
            perfil = new Perfil(pedido.Nome, pedido.Permissoes, catalogo);
        }
        catch (ArgumentException e) when (e.ParamName is "nome" or "permissoes")
        {
            return Recusar(StatusCodes.Status400BadRequest, Recusa.Mensagem(e));
        }

        if (!Cabe(perfil, acesso))
        {
            return Recusar(StatusCodes.Status403Forbidden, MensagemNaoCabe);
        }

        var nome = perfil.Nome;
        if (await NomeUsado(contexto, null, nome, ct))
        {
            return Recusar(StatusCodes.Status409Conflict, MensagemNomeRepetido);
        }

        contexto.Add(perfil);
        try
        {
            await contexto.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e is not DbUpdateConcurrencyException)
        {
            // Corrida com o mesmo nome: o perdedor relê e responde 409; sem repetido, a excepção sobe (500).
            contexto.ChangeTracker.Clear();
            if (await NomeUsado(contexto, null, nome, ct))
            {
                return Recusar(StatusCodes.Status409Conflict, MensagemNomeRepetido);
            }

            throw;
        }

        return TypedResults.Created((string?)null, Resposta(perfil));
    }

    private static async Task<IResult> AlterarAsync(
        Guid id,
        PedidoAlterarPerfil pedido,
        SiGestaoDbContext contexto,
        CatalogoPermissoes catalogo,
        AcessoActual acesso,
        CancellationToken ct)
    {
        if (pedido.Nome is null || pedido.Permissoes is null)
        {
            return Recusar(StatusCodes.Status400BadRequest, MensagemCorpo);
        }

        var perfil = await LerAsync(contexto, id, ct);
        if (Recusado(perfil, acesso) is { } recusa)
        {
            return recusa;
        }

        if (perfil!.Versao != pedido.Versao)
        {
            return Recusar(StatusCodes.Status409Conflict, MensagemVersao);
        }

        try
        {
            perfil.Nome = pedido.Nome;
            perfil.DefinirPermissoes(pedido.Permissoes, catalogo);
        }
        catch (ArgumentException e) when (e.ParamName is "nome" or "permissoes")
        {
            return Recusar(StatusCodes.Status400BadRequest, Recusa.Mensagem(e));
        }

        if (!Cabe(perfil, acesso))
        {
            return Recusar(StatusCodes.Status403Forbidden, MensagemNaoCabe);
        }

        var nome = perfil.Nome;
        if (await NomeUsado(contexto, id, nome, ct))
        {
            return Recusar(StatusCodes.Status409Conflict, MensagemNomeRepetido);
        }

        // Só mudar as linhas das permissões não marca o perfil: força-se para a versão subir e ser conferida.
        contexto.Entry(perfil).Property(p => p.Versao).IsModified = true;
        try
        {
            await contexto.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Recusar(StatusCodes.Status409Conflict, MensagemVersao);
        }
        catch (DbUpdateException)
        {
            contexto.ChangeTracker.Clear();
            if (!await contexto.Set<Perfil>().AsNoTracking().AnyAsync(p => p.Id == id && p.Versao == pedido.Versao, ct))
            {
                return Recusar(StatusCodes.Status409Conflict, MensagemVersao);
            }

            if (await NomeUsado(contexto, id, nome, ct))
            {
                return Recusar(StatusCodes.Status409Conflict, MensagemNomeRepetido);
            }

            throw;
        }

        return TypedResults.Ok(Resposta(perfil));
    }

    private static async Task<IResult> ApagarAsync(Guid id, SiGestaoDbContext contexto, AcessoActual acesso, CancellationToken ct)
    {
        var perfil = await LerAsync(contexto, id, ct);
        if (Recusado(perfil, acesso) is { } recusa)
        {
            return recusa;
        }

        if (await EmUso(contexto, id, ct))
        {
            return Recusar(StatusCodes.Status409Conflict, MensagemEmUso);
        }

        contexto.Remove(perfil!);
        try
        {
            await contexto.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Recusar(StatusCodes.Status409Conflict, MensagemVersao);
        }
        catch (DbUpdateException)
        {
            contexto.ChangeTracker.Clear();
            if (await EmUso(contexto, id, ct))
            {
                return Recusar(StatusCodes.Status409Conflict, MensagemEmUso);
            }

            throw;
        }

        return TypedResults.NoContent();
    }

    private static Task<Perfil?> LerAsync(SiGestaoDbContext contexto, Guid id, CancellationToken ct) =>
        contexto.Set<Perfil>().AsTracking().Include(p => p.Permissoes).SingleOrDefaultAsync(p => p.Id == id, ct);

    /// <summary>A recusa de um perfil que não existe, é o Administrador ou não cabe no autor; nulo se segue.</summary>
    private static ProblemHttpResult? Recusado(Perfil? perfil, AcessoActual acesso) => perfil switch
    {
        null => Recusar(StatusCodes.Status404NotFound, "O perfil não existe."),
        { Administrador: true } => Recusar(StatusCodes.Status409Conflict, "O perfil Administrador não se altera nem se apaga."),
        _ when !Cabe(perfil, acesso) => Recusar(StatusCodes.Status403Forbidden, MensagemNaoCabe),
        _ => null,
    };

    private static bool Cabe(Perfil perfil, AcessoActual acesso) => perfil.Permissoes.All(p => acesso.Tem(p.Permissao));

    private static Task<bool> NomeUsado(SiGestaoDbContext contexto, Guid? excepto, string nome, CancellationToken ct) =>
        contexto.Set<Perfil>().AsNoTracking().AnyAsync(p => p.Nome == nome && p.Id != excepto, ct);

    private static Task<bool> EmUso(SiGestaoDbContext contexto, Guid id, CancellationToken ct) =>
        contexto.Set<Acesso>().AsNoTracking().AnyAsync(a => a.PerfilId == id, ct);

    private static RespostaPerfil Resposta(Perfil p) =>
        new(p.Id, p.Nome, p.Administrador, [.. p.Permissoes.Select(l => l.Permissao).Order(StringComparer.Ordinal)], p.Versao);

    private static ProblemHttpResult Recusar(int estado, string detalhe) => TypedResults.Problem(detalhe, statusCode: estado);
}
