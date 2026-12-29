using System.Security.Claims;
using System.Security.Cryptography;

using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Externos;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Core.Auditoria;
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
    private const string MensagemCorridaConta = "A conta mudou entretanto; abra o link de novo.";
    private const string MensagemTokenInvalido = "O link do convite é inválido ou expirou.";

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

        v1.MapGroup(Rota).AllowAnonymous().WithTags("Segurança — Convites").WithMetadata(LimiteCorpo.Instancia)
            .MapPost("/aceitar", AceitarAsync)
            .WithSummary("Aceitar um convite")
            .WithDescription("Aceita o convite com o token do link. Se o email não tem conta, cria-a (com o nome e a palavra-passe do pedido, ou com o nome e o bloco «externo» de um fornecedor, sem palavra-passe; nunca os dois, 400; já confirmada) e devolve os tokens; um par fornecedor/chave já associado a outra conta dá 409. Se a conta já existe e está confirmada, dá o acesso e responde 200 sem corpo, sem mudar nada na conta, e o bloco «externo» ignora-se (mas um bloco inválido dá 400). Fornecedor desligado: 404. O Facebook aceita o token de acesso clássico ou o ID token do Limited Login; o clássico também pede o nonce. Nunca associa sozinho nem regista, e dá 503 se o Graph não responder (só no clássico).")
            .Produces<AccessTokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(LimitesPedidos.Publico)
            .WithMetadata(CausaFornecedorExterno.Instancia)
            .ExigeEnvioEmail();
    }

    private static async Task<IResult> AceitarAsync(
        PedidoAceitarConvite pedido,
        SiGestaoDbContext contexto,
        IServiceScopeFactory ambitos,
        [FromServices] ContextoAuditoria auditoria,
        IDataProtectionProvider protecao,
        SignInManager<Utilizador> sessoes,
        ValidadorTokensExternos validador,
        OpcoesIdentidade opcoes,
        TimeProvider relogio,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(pedido.Token))
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique o token.");
        }

        // Antes de validar o token do convite e o do fornecedor: uma recusa não gasta o nonce.
        FormaEntrada forma = default;
        if (pedido.Externo is { } bloco)
        {
            if (!string.IsNullOrEmpty(pedido.PalavraPasse))
            {
                return Recusar(StatusCodes.Status400BadRequest, "Indique a palavra-passe ou o fornecedor, não os dois.");
            }

            if (string.IsNullOrEmpty(bloco.Fornecedor) || string.IsNullOrEmpty(bloco.Token) || string.IsNullOrEmpty(bloco.Nonce)
                || bloco.Token.Length > LoginsExternosEndpoints.MaximoToken || bloco.Nonce.Length > LoginsExternosEndpoints.MaximoNonce
                || !ValidadorTokensExternos.TentarFornecedor(bloco.Fornecedor, out forma) || forma == FormaEntrada.ChaveAcesso)
            {
                return Recusar(StatusCodes.Status400BadRequest, LoginsExternosEndpoints.MensagemCampos);
            }

            if (!opcoes.Activa(forma))
            {
                return Recusar(StatusCodes.Status404NotFound, ExigenciaFormaEntrada.Mensagem);
            }
        }

        Guid id;
        try
        {
            var texto = protecao.CreateProtector(PropositoToken).ToTimeLimitedDataProtector().Unprotect(pedido.Token);
            if (!Guid.TryParseExact(texto, "N", out id))
            {
                return Recusar(StatusCodes.Status400BadRequest, MensagemTokenInvalido);
            }
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            return Recusar(StatusCodes.Status400BadRequest, MensagemTokenInvalido);
        }

        // Anónimo: sem empresa activa, lê-se o convite por cima do filtro para saber a empresa (ADR 0015).
        var convite = await contexto.Set<Convite>().IgnoreQueryFilters([ModeloExtensions.FiltroEmpresa]).AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new { c.EmpresaId, c.Email, c.EmailNormalizado, c.Versao, c.Estado, c.ExpiraEm })
            .FirstOrDefaultAsync(ct);
        if (convite is null)
        {
            return Recusar(StatusCodes.Status400BadRequest, MensagemTokenInvalido);
        }

        // Fora da estratégia: o nonce é de uso único e uma repetição reutiliza a identidade já validada.
        IdentidadeExterna? identidade = null;
        if (pedido.Externo is { } externo)
        {
            // Recusas do 3b antes de gastar o nonce; as da transacção ficam, por causa das corridas.
            if (convite.Estado != EstadoConvite.Pendente)
            {
                return Recusar(StatusCodes.Status409Conflict, AcessosEndpoints.MensagemConviteNaoPendente);
            }

            if (relogio.GetUtcNow().UtcDateTime >= convite.ExpiraEm)
            {
                return Recusar(StatusCodes.Status409Conflict, AcessosEndpoints.MensagemConviteExpirado);
            }

            if (await contexto.Set<Utilizador>().AsNoTracking().AnyAsync(u => u.EmailNormalizado == convite.EmailNormalizado && !u.EmailConfirmado, ct))
            {
                return Recusar(StatusCodes.Status409Conflict, AcessosEndpoints.MensagemContaPorConfirmar);
            }

            try
            {
                identidade = await validador.ValidarAsync(forma, externo.Token, externo.Nonce, ct);
            }
            catch (FornecedorIndisponivelException)
            {
                return Recusar(StatusCodes.Status503ServiceUnavailable, LoginsExternosEndpoints.MensagemIndisponivel);
            }

            if (identidade is null)
            {
                return Recusar(StatusCodes.Status400BadRequest, LoginsExternosEndpoints.MensagemRecusado);
            }
        }

        await using var ambito = ambitos.CreateAsyncScope();
        // Uma só vez, fora da estratégia: o âmbito serve todas as tentativas e, depois de gravar, já não aceita a cópia.
        ambito.ServiceProvider.GetRequiredService<ContextoAuditoria>().CopiarDe(auditoria);
        ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(convite.EmpresaId);
        var contextoEmpresa = ambito.ServiceProvider.GetRequiredService<SiGestaoDbContext>();
        var utilizadores = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
        Utilizador? criada = null;
        var contaNova = false;
        Guid? existente = null;
        var resultado = await AcessosEndpoints.EscreverSemCorridaAsync(
            contextoEmpresa,
            "O convite foi alterado entretanto; abra o link mais recente.",
            async ct =>
            {
                criada = null;
                contaNova = false;
                existente = null;
                var contaId = await contextoEmpresa.Set<Utilizador>().AsNoTracking()
                    .Where(u => u.EmailNormalizado == convite.EmailNormalizado)
                    .Select(u => (Guid?)u.Id)
                    .FirstOrDefaultAsync(ct);
                if (contaId is null)
                {
                    if (string.IsNullOrEmpty(pedido.Nome) || (identidade is null && string.IsNullOrEmpty(pedido.PalavraPasse)))
                    {
                        return Recusar(StatusCodes.Status400BadRequest, identidade is null ? "Indique o nome e a palavra-passe." : "Indique o nome.");
                    }

                    Utilizador nova;
                    try
                    {
                        nova = new Utilizador(pedido.Nome, convite.Email) { EmailConfirmado = true };
                    }
                    catch (ArgumentException e)
                    {
                        return Recusar(StatusCodes.Status400BadRequest, Recusa.Mensagem(e));
                    }

                    // Antes do bloqueio do Administrador, que o GestorConvites toma a seguir.
                    // A corrida no índice do email rebenta dentro do CreateAsync: contaNova tem de estar já marcada.
                    contaNova = true;
                    var criacao = identidade is null ? await utilizadores.CreateAsync(nova, pedido.PalavraPasse!) : await utilizadores.CreateAsync(nova);
                    if (!criacao.Succeeded)
                    {
                        return UtilizadoresEndpoints.RecusarCriacao(criacao, MensagemCorridaConta);
                    }

                    if (identidade is not null && await AssociarAsync(contextoEmpresa, utilizadores, nova, identidade) is { } recusa)
                    {
                        return recusa;
                    }

                    criada = nova;
                    contaId = nova.Id;
                }
                else
                {
                    existente = contaId;
                }

                await GestorConvites.AceitarAsync(contextoEmpresa, id, convite.Versao, contaId.Value, relogio, ct);
                return TypedResults.Ok();
            },
            // Só a corrida real: conta nova (o rollback apagou-a, logo existir é corrida) ou conta existente que já tem acesso nesta empresa.
            async ct2 => contaNova
                ? await contextoEmpresa.Set<Utilizador>().AsNoTracking().AnyAsync(u => u.EmailNormalizado == convite.EmailNormalizado, ct2)
                    || (identidade is not null && await LoginExterno.ProcurarPorChave(contextoEmpresa.Set<LoginExterno>().AsNoTracking(), identidade.Fornecedor, identidade.Chave).AnyAsync(l => l.RemovidoEm == null, ct2))
                : await contextoEmpresa.Set<Acesso>().AsNoTracking().AnyAsync(a => a.UtilizadorId == existente, ct2),
            ct,
            MensagemCorridaConta);
        return criada is not null && resultado is IStatusCodeHttpResult { StatusCode: < 400 }
            ? TypedResults.SignIn(await sessoes.CreateUserPrincipalAsync(criada), authenticationScheme: IdentityConstants.BearerScheme)
            : resultado;
    }

    // Mesmas traduções da associação autenticada; a conta nova ainda não tem outro login.
    private static async Task<IResult?> AssociarAsync(SiGestaoDbContext contexto, UserManager<Utilizador> utilizadores, Utilizador nova, IdentidadeExterna identidade)
    {
        try
        {
            var resultado = await utilizadores.AddLoginAsync(nova, new InformacaoLoginExterno(identidade.Fornecedor, identidade.Chave, identidade.Email));
            if (resultado.Succeeded)
            {
                return null;
            }

            if (resultado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.LoginAlreadyAssociated)))
            {
                return Recusar(StatusCodes.Status409Conflict, LoginsExternosEndpoints.MensagemJaAssociada);
            }

            return resultado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure))
                ? Recusar(StatusCodes.Status409Conflict, MensagemCorridaConta)
                : Recusar(StatusCodes.Status400BadRequest, string.Join(' ', resultado.Errors.Select(e => e.Description)));
        }
        catch (ArgumentException)
        {
            return Recusar(StatusCodes.Status400BadRequest, LoginsExternosEndpoints.MensagemRecusado);
        }
        catch (InvalidOperationException)
        {
            // Só é corrida se o par já está activo; qualquer outra falha segue.
            contexto.ChangeTracker.Clear();
            if (await LoginExterno.ProcurarPorChave(contexto.Set<LoginExterno>().AsNoTracking(), identidade.Fornecedor, identidade.Chave).AnyAsync(l => l.RemovidoEm == null))
            {
                return Recusar(StatusCodes.Status409Conflict, LoginsExternosEndpoints.MensagemJaAssociada);
            }

            throw;
        }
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
