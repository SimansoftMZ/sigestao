using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;

using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Registar, listar, renomear e apagar as chaves de acesso do próprio utilizador. Não valem com a palavra-passe temporária e só existem com <c>Identidade:Passkeys</c> configurado.</summary>
internal static partial class ChavesAcessoEndpoints
{
    /// <summary>Propósito do estado do registo; ligado ao utilizador pelo sub-propósito.</summary>
    internal const string PropositoRegisto = "Simansoft.SiGestao.RegistoChaveAcesso";

    private const int Maximo = 20;
    private const string MensagemEstado = "O pedido expirou ou já foi usado. Peça opções novas.";
    internal const string MensagemNaoAceite = "A chave de acesso não foi aceite.";
    private const string MensagemRepetida = "Esta chave de acesso já está registada.";
    private const string MensagemLimite = "Já tem 20 chaves de acesso: apague uma antes de registar outra.";
    private const string MensagemInexistente = "A chave de acesso não existe.";

    public static void MapChavesAcesso(this RouteGroupBuilder v1)
    {
        var grupo = v1.MapGroup("/seguranca/eu/chaves-acesso").Exigir(new ExigenciaPedido()).ExigeFormaEntrada(FormaEntrada.ChaveAcesso).WithTags("Segurança — Chaves de acesso");
        grupo.MapPost("/opcoes", OpcoesAsync)
            .WithSummary("Pedir as opções para registar uma chave de acesso")
            .WithDescription("Devolve as opções de criação da credencial (WebAuthn) e um estado de uso único, válido 5 minutos, a devolver no registo; exige sessão recente.")
            .Produces<RespostaOpcoesChaveAcesso>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ExigeSessaoRecente();
        grupo.MapPost(string.Empty, RegistarAsync)
            .WithSummary("Registar uma chave de acesso")
            .WithDescription("Valida a credencial contra o estado das opções e regista-a com o nome dado; no máximo 20 por utilizador e 30 tentativas por hora. Exige sessão recente e avisa o utilizador por email.")
            .Produces<RespostaChaveAcesso>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ExigeSessaoRecente();
        grupo.MapGet(string.Empty, ListarAsync)
            .WithSummary("Listar as chaves de acesso")
            .WithDescription("Devolve as chaves de acesso do utilizador, da mais antiga para a mais recente, sem a chave pública.")
            .Produces<IReadOnlyList<RespostaChaveAcesso>>(StatusCodes.Status200OK);
        grupo.MapPut("/{id:guid}", RenomearAsync)
            .WithSummary("Renomear uma chave de acesso")
            .WithDescription("Muda o nome de uma chave de acesso do utilizador; uma alteração simultânea da mesma chave dá 409.")
            .Produces<RespostaChaveAcesso>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict);
        grupo.MapDelete("/{id:guid}", ApagarAsync)
            .WithSummary("Apagar uma chave de acesso")
            .WithDescription("Apaga a chave se a conta ficar com outra forma de entrar; exige sessão recente, termina as outras sessões e devolve um novo par de tokens.")
            .Produces<AccessTokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ExigeSessaoRecente();
    }

    private static ITimeLimitedDataProtector Protector(IDataProtectionProvider protecao, Guid utilizadorId) =>
        protecao.CreateProtector(PropositoRegisto, utilizadorId.ToString("N")).ToTimeLimitedDataProtector();

    private static async Task<IResult> OpcoesAsync(
        ClaimsPrincipal quem,
        SiGestaoDbContext contexto,
        UserManager<Utilizador> utilizadores,
        IPasskeyHandler<Utilizador> passkeys,
        IDataProtectionProvider protecao,
        HttpContext http,
        CancellationToken ct)
    {
        if (await utilizadores.GetUserAsync(quem) is not { Email: { } email } utilizador)
        {
            return Recusar(StatusCodes.Status401Unauthorized, AutenticacaoEndpoints.MensagemRenovacao);
        }

        if (await contexto.Set<ChaveAcesso>().AsNoTracking().CountAsync(c => c.UtilizadorId == utilizador.Id, ct) >= Maximo)
        {
            return Recusar(StatusCodes.Status409Conflict, MensagemLimite);
        }

        var resultado = await passkeys.MakeCreationOptionsAsync(
            new PasskeyUserEntity { Id = utilizador.Id.ToString("D"), Name = email, DisplayName = utilizador.Nome },
            http);
        var estado = Protector(protecao, utilizador.Id).Protect(resultado.AttestationState ?? throw new InvalidOperationException("O handler não devolveu o estado."), TimeSpan.FromMinutes(5));
        using var opcoes = JsonDocument.Parse(resultado.CreationOptionsJson);
        return TypedResults.Ok(new RespostaOpcoesChaveAcesso(opcoes.RootElement.Clone(), estado));
    }

    private static async Task<IResult> RegistarAsync(
        PedidoRegistarChaveAcesso pedido,
        ClaimsPrincipal quem,
        SiGestaoDbContext contexto,
        UserManager<Utilizador> utilizadores,
        IPasskeyHandler<Utilizador> passkeys,
        IDataProtectionProvider protecao,
        RegistoUsoUnico usados,
        FilaEmail fila,
        LimitesPedidos limites,
        ILoggerFactory logs,
        HttpContext http,
        CancellationToken ct)
    {
        if (!NomeValido(pedido.Nome, out var mensagemNome))
        {
            return Recusar(StatusCodes.Status400BadRequest, mensagemNome);
        }

        if (pedido.Credencial.ValueKind != JsonValueKind.Object || string.IsNullOrEmpty(pedido.Estado))
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique a credencial e o estado.");
        }

        if (await utilizadores.GetUserAsync(quem) is not { } utilizador)
        {
            return Recusar(StatusCodes.Status401Unauthorized, AutenticacaoEndpoints.MensagemRenovacao);
        }

        string estado;
        DateTimeOffset validoAte;
        try
        {
            estado = Protector(protecao, utilizador.Id).Unprotect(pedido.Estado, out validoAte);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            return Recusar(StatusCodes.Status400BadRequest, MensagemEstado);
        }

        // Só aqui: um pedido ou estado inválido nunca ocupa o registo de uso único; o 429 não gasta o estado.
        if (!limites.TentarRegistoChaveAcesso($"utilizador:{utilizador.Id:N}", out var esperar))
        {
            return LimitesPedidos.Recusar(http, esperar);
        }

        if (!usados.TentarUsar(RegistoUsoUnico.PrefixoRegistoChaveAcesso, estado, validoAte))
        {
            return Recusar(StatusCodes.Status400BadRequest, MensagemEstado);
        }

        byte[] credencialId;
        try
        {
            credencialId = pedido.Credencial.TryGetProperty("rawId", out var rawId) && rawId.ValueKind == JsonValueKind.String
                ? Base64Url.DecodeFromChars(rawId.GetString()!)
                : [];
        }
        catch (FormatException)
        {
            credencialId = [];
        }

        if (credencialId.Length is 0 or > 1024)
        {
            return Recusar(StatusCodes.Status400BadRequest, MensagemNaoAceite);
        }

        if (await ExisteAsync(contexto, credencialId, ct))
        {
            return Recusar(StatusCodes.Status409Conflict, MensagemRepetida);
        }

        if (await contexto.Set<ChaveAcesso>().AsNoTracking().CountAsync(c => c.UtilizadorId == utilizador.Id, ct) >= Maximo)
        {
            return Recusar(StatusCodes.Status409Conflict, MensagemLimite);
        }

        var atestacao = await passkeys.PerformAttestationAsync(new PasskeyAttestationContext
        {
            HttpContext = http,
            CredentialJson = pedido.Credencial.GetRawText(),
            AttestationState = estado,
        });
        if (!atestacao.Succeeded)
        {
            if (http.Items.ContainsKey(AutenticacaoEndpoints.OrigemRecusada))
            {
                var log = logs.CreateLogger(typeof(ChavesAcessoEndpoints));
                AvisarOrigemRecusada(log);
            }

            return Recusar(StatusCodes.Status400BadRequest, MensagemNaoAceite);
        }

        var passkey = atestacao.Passkey;
        if (!passkey.CredentialId.AsSpan().SequenceEqual(credencialId))
        {
            return Recusar(StatusCodes.Status400BadRequest, MensagemNaoAceite);
        }

        passkey.Name = pedido.Nome;
        try
        {
            var resultado = await utilizadores.AddOrUpdatePasskeyAsync(utilizador, passkey);
            if (!resultado.Succeeded)
            {
                return Recusar(StatusCodes.Status409Conflict, EuEndpoints.MensagemConflito);
            }
        }
        catch (ArgumentException e)
        {
            return Recusar(StatusCodes.Status400BadRequest, Recusa.Mensagem(e));
        }
        catch (DbUpdateException)
        {
            // Credencial gravada entretanto por outro pedido: o índice único recusa; qualquer outra falha segue.
            contexto.ChangeTracker.Clear();
            if (await ExisteAsync(contexto, credencialId, ct))
            {
                return Recusar(StatusCodes.Status409Conflict, MensagemRepetida);
            }

            throw;
        }

        fila.Avisar(utilizador, e => ModelosEmail.ChaveAcessoRegistada(e, utilizador.Nome));
        var chave = await ChaveAcesso.ProcurarPorCredencial(contexto.Set<ChaveAcesso>().AsNoTracking(), credencialId)
            .Select(c => new RespostaChaveAcesso(c.Id, c.Nome, c.CriadaEm, c.UltimaUtilizacaoEm))
            .SingleAsync(ct);
        return TypedResults.Created((string?)null, chave);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Registo de chave de acesso recusado: origem recusada.")]
    private static partial void AvisarOrigemRecusada(ILogger logger);

    private static async Task<IResult> ListarAsync(ClaimsPrincipal quem, SiGestaoDbContext contexto, UserManager<Utilizador> utilizadores, CancellationToken ct)
    {
        _ = Guid.TryParse(utilizadores.GetUserId(quem), out var id);
        IReadOnlyList<RespostaChaveAcesso> chaves = await contexto.Set<ChaveAcesso>().AsNoTracking()
            .Where(c => c.UtilizadorId == id)
            .OrderBy(c => c.CriadaEm).ThenBy(c => c.Id)
            .Select(c => new RespostaChaveAcesso(c.Id, c.Nome, c.CriadaEm, c.UltimaUtilizacaoEm))
            .ToListAsync(ct);
        return TypedResults.Ok(chaves);
    }

    private static async Task<IResult> RenomearAsync(Guid id, PedidoRenomearChaveAcesso pedido, ClaimsPrincipal quem, SiGestaoDbContext contexto, UserManager<Utilizador> utilizadores, CancellationToken ct)
    {
        _ = Guid.TryParse(utilizadores.GetUserId(quem), out var utilizadorId);
        var chave = await contexto.Set<ChaveAcesso>().AsTracking().FirstOrDefaultAsync(c => c.Id == id && c.UtilizadorId == utilizadorId, ct);
        if (chave is null)
        {
            return Recusar(StatusCodes.Status404NotFound, MensagemInexistente);
        }

        if (!NomeValido(pedido.Nome, out var mensagemNome))
        {
            return Recusar(StatusCodes.Status400BadRequest, mensagemNome);
        }

        chave.Nome = pedido.Nome;
        try
        {
            await contexto.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Recusar(StatusCodes.Status409Conflict, EuEndpoints.MensagemConflito);
        }

        return TypedResults.Ok(new RespostaChaveAcesso(chave.Id, chave.Nome, chave.CriadaEm, chave.UltimaUtilizacaoEm));
    }

    private static async Task<IResult> ApagarAsync(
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

        // Antes da transacção: a forma a retirar conta sempre, por isso uma chave alheia não chega ao gestor.
        if (!await contexto.Set<ChaveAcesso>().AsNoTracking().AnyAsync(c => c.Id == id && c.UtilizadorId == utilizadorId, ct))
        {
            return Recusar(StatusCodes.Status404NotFound, MensagemInexistente);
        }

        Utilizador? relido = null;
        var recusa = await contexto.Database.CreateExecutionStrategy().ExecuteAsync<IResult?>(async ct =>
        {
            contexto.ChangeTracker.Clear();
            await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
            try
            {
                var utilizador = await GestorFormasEntrada.BloquearParaRetirarAsync(contexto, utilizadorId, true, opcoes.FornecedoresActivos, ct);
                var chave = await contexto.Set<ChaveAcesso>().AsTracking().FirstOrDefaultAsync(c => c.Id == id && c.UtilizadorId == utilizadorId, ct);
                if (chave is null)
                {
                    return Recusar(StatusCodes.Status404NotFound, MensagemInexistente);
                }

                // A chave e o carimbo gravam-se juntos, no UpdateAsync do store.
                contexto.Remove(chave);
                var resultado = await utilizadores.UpdateSecurityStampAsync(utilizador);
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

        fila.Avisar(relido!, e => ModelosEmail.ChaveAcessoRemovida(e, relido!.Nome));
        return await EuEndpoints.EntrarComTokensAsync(sessoes, relido!, quem);
    }

    private static Task<bool> ExisteAsync(SiGestaoDbContext contexto, byte[] credencialId, CancellationToken ct) =>
        ChaveAcesso.ProcurarPorCredencial(contexto.Set<ChaveAcesso>().AsNoTracking(), credencialId).AnyAsync(ct);

    // A regra é a da ChaveAcesso, que só a valida ao construir.
    private static bool NomeValido(string? nome, out string mensagem)
    {
        mensagem = string.Empty;
        try
        {
            _ = new ChaveAcesso(Guid.NewGuid(), [1], [1], 0, null, new byte[16], false, false, false, [1], [1], nome!, DateTime.UnixEpoch);
            return true;
        }
        catch (ArgumentException e)
        {
            mensagem = Recusa.Mensagem(e);
            return false;
        }
    }

    private static ProblemHttpResult Recusar(int estado, string detalhe) => TypedResults.Problem(detalhe, statusCode: estado);
}
