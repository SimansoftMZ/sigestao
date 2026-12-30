using System.Security.Cryptography;
using System.Text.Json;

using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Externos;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Endpoints <c>entrar</c> e <c>renovar</c>, anónimos; os tokens emitem-se sempre pelo <see cref="SignInManager{TUser}"/>.</summary>
internal static partial class AutenticacaoEndpoints
{
    /// <summary>Propósito do estado da entrada com chave de acesso; sem sub-propósito, porque ainda não há utilizador.</summary>
    internal const string PropositoEntradaChaveAcesso = "Simansoft.SiGestao.EntradaChaveAcesso";

    /// <summary>Marca em <see cref="HttpContext.Items"/> de que a origem da chave de acesso foi recusada.</summary>
    internal const string OrigemRecusada = "Simansoft.SiGestao.OrigemRecusada";

    private const string FalhaOrigem = "origem recusada";
    private const string MensagemGenerica = "O email ou a palavra-passe estão errados, ou a conta está temporariamente bloqueada.";
    internal const string MensagemRenovacao = "A sessão terminou. Entre de novo.";

    // Hash fixo, calculado uma vez, para igualar o tempo de resposta quando não se confere a palavra-passe: email desconhecido, utilizador inactivo, sem palavra-passe ou conta bloqueada.
    private static readonly Utilizador Isco = new("Isco", "isco@exemplo.invalid");
    private static string? _hashIsco;

    public static void MapAutenticacao(this RouteGroupBuilder v1)
    {
        var grupo = v1.MapGroup("/seguranca/autenticacao").AllowAnonymous().WithTags("Segurança — Autenticação").WithMetadata(LimiteCorpo.Instancia);
        grupo.MapPost("/entrar", EntrarAsync)
            .WithSummary("Entrar")
            .WithDescription("Autentica com o email e a palavra-passe e devolve o token de acesso e o de renovação.")
            .Produces<AccessTokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .RequireRateLimiting(LimitesPedidos.Autenticacao)
            .ComCaptcha();
        grupo.MapPost("/renovar", RenovarAsync)
            .WithSummary("Renovar a sessão")
            .WithDescription("Troca o token de renovação por um novo par de tokens, se a sessão ainda for válida.")
            .Produces<AccessTokenResponse>(StatusCodes.Status200OK)
            .RequireRateLimiting(LimitesPedidos.Autenticacao)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        var chave = grupo.MapGroup("/chave-acesso").ExigeFormaEntrada(FormaEntrada.ChaveAcesso);
        chave.MapPost("/opcoes", OpcoesChaveAcessoAsync)
            .WithSummary("Pedir as opções para entrar com uma chave de acesso")
            .WithDescription("Devolve as opções de pedido da credencial (WebAuthn) e um estado de uso único, válido 5 minutos, a devolver na entrada.")
            .Produces<RespostaOpcoesChaveAcesso>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(LimitesPedidos.Autenticacao);
        chave.MapPost(string.Empty, EntrarChaveAcessoAsync)
            .WithSummary("Entrar com uma chave de acesso")
            .WithDescription("Valida a asserção contra o estado das opções e devolve o token de acesso e o de renovação. Toda a falha responde 401 e conta nas falhas de entrada do IP.")
            .Produces<AccessTokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(LimitesPedidos.Autenticacao);
        grupo.MapPost("/externo/nonce", NonceExterno)
            .WithSummary("Pedir um nonce para entrar com um fornecedor externo")
            .WithDescription("Devolve um nonce de uso único, válido 10 minutos, para o cliente pedir ao fornecedor um ID token e o devolver com o nonce. Responde 404 se nenhum fornecedor externo estiver configurado.")
            .Produces<RespostaNonceExterno>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(LimitesPedidos.Autenticacao);
        grupo.MapPost("/externo", EntradaExternaEndpoints.EntrarAsync)
            .WithSummary("Entrar com um fornecedor externo")
            .WithDescription("Troca o ID token e o nonce do fornecedor pelo token de acesso e o de renovação: entra pelo login associado, ou associa-o a uma conta com o email confirmado se o fornecedor garante o email, e avisa por email. Sem conta nem login, com o email garantido e o auto-registo ligado, responde 202 com o token de registo para concluir em registo/concluir. Token ou nonce recusado e conta não associada respondem 401 e contam nas falhas de entrada do IP; uma alteração simultânea responde 409 e pede um nonce novo. O Facebook aceita o token de acesso clássico ou o ID token do Limited Login; o clássico também pede o nonce (que não vai no token). Nunca associa sozinho nem regista, e se o fornecedor não responder, dá 503, sem contar nas falhas de entrada.")
            .Produces<AccessTokenResponse>(StatusCodes.Status200OK)
            .Produces<RespostaRegistoExterno>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .RequireRateLimiting(LimitesPedidos.Autenticacao);
        grupo.MapGet("/metodos", (OpcoesIdentidade o) => TypedResults.Ok(Metodos(o)))
            .WithSummary("Formas de entrar disponíveis")
            .WithDescription("Diz que formas de entrar a instalação tem configuradas e, para cada fornecedor externo, os client ID que aceita. Nunca devolve segredos.")
            .Produces<RespostaMetodosAutenticacao>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(LimitesPedidos.Metodos);
        grupo.MapPost("/confirmar-email", ConfirmarEmailAsync)
            .WithSummary("Confirmar o email")
            .WithDescription("Confirma o email com o utilizador e o token do link recebido. Termina as sessões abertas do utilizador.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(LimitesPedidos.Publico)
            .ExigeEnvioEmail();
        grupo.MapPost("/recuperar", RecuperarAsync)
            .WithSummary("Pedir a recuperação da palavra-passe")
            .WithDescription("Envia o link de recuperação se o email for de uma conta activa e confirmada; responde sempre 202, para não revelar que contas existem. No máximo 3 por hora por email.")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(LimitesPedidos.Publico)
            .ComCaptcha()
            .ExigeEnvioEmail();
        grupo.MapPost("/redefinir", RedefinirAsync)
            .WithSummary("Redefinir a palavra-passe com o link")
            .WithDescription("Define a palavra-passe nova com o utilizador e o token do link, desbloqueia a conta e termina todas as sessões.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(LimitesPedidos.Publico)
            .ExigeEnvioEmail();
    }

    private static RespostaMetodosAutenticacao Metodos(OpcoesIdentidade o)
    {
        // Pela ordem de FormaEntrada.
        var fornecedores = new List<RespostaFornecedorExterno>();
        if (o.Microsoft is { } microsoft)
        {
            fornecedores.Add(new(nameof(FormaEntrada.Microsoft), [microsoft.ClientId]));
        }

        if (o.Google is { } google)
        {
            fornecedores.Add(new(nameof(FormaEntrada.Google), google.ClientIds));
        }

        if (o.Apple is { } apple)
        {
            fornecedores.Add(new(nameof(FormaEntrada.Apple), apple.ClientIds));
        }

        if (o.Facebook is { } facebook)
        {
            fornecedores.Add(new(nameof(FormaEntrada.Facebook), [facebook.AppId]));
        }

        return new RespostaMetodosAutenticacao(true, o.ChavesAcesso is not null, fornecedores);
    }

    private static async Task<IResult> RecuperarAsync(PedidoRecuperarPalavraPasse pedido, UserManager<Utilizador> utilizadores, LimitesPedidos limites, FilaEmail fila, OpcoesEmail opcoes, HttpContext contexto)
    {
        if (string.IsNullOrEmpty(pedido.Email))
        {
            return TypedResults.Problem("Indique o email.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (!PodePesquisar(utilizadores, pedido.Email))
        {
            return TypedResults.Accepted((string?)null);
        }

        // Antes de procurar, e também para emails sem conta: o 429 não revela nada.
        if (!limites.TentarEnvioPublico($"email:{utilizadores.NormalizeEmail(pedido.Email)}", out var esperar))
        {
            return LimitesPedidos.Recusar(contexto, esperar);
        }

        if (await utilizadores.FindByEmailAsync(pedido.Email) is { Activo: true, EmailConfirmado: true, Email: { } email } utilizador)
        {
            var token = await utilizadores.GeneratePasswordResetTokenAsync(utilizador);
            var link = ModelosEmail.Link(opcoes, "/palavra-passe/redefinir", ("utilizador", utilizador.Id.ToString()), ("token", token));
            fila.Enfileirar(ModelosEmail.Recuperacao(email, utilizador.Nome, link));
        }

        return TypedResults.Accepted((string?)null);
    }

    private static async Task<IResult> RedefinirAsync(PedidoConcluirRecuperacao pedido, SiGestaoDbContext contexto, UserManager<Utilizador> utilizadores, IUserStore<Utilizador> loja, FilaEmail fila, CancellationToken ct)
    {
        // Sempre a mesma resposta, para não dizer se o utilizador existe.
        var invalido = TypedResults.Problem("O link de recuperação é inválido ou expirou.", statusCode: StatusCodes.Status400BadRequest);
        if (string.IsNullOrEmpty(pedido.Token)
            || string.IsNullOrEmpty(pedido.PalavraPasse)
            || await utilizadores.FindByIdAsync(pedido.UtilizadorId.ToString()) is not { Activo: true } utilizador)
        {
            return invalido;
        }

        // Antes do ResetPasswordAsync, que confere o token e grava na mesma chamada.
        GestorAuditoria.Registar(contexto, "Seguranca.RecuperacaoConcluida", utilizador.Id, null);

        // Em memória (o store não grava); o ResetPasswordAsync grava tudo num só SaveChanges.
        var bloqueio = (IUserLockoutStore<Utilizador>)loja;
        await bloqueio.ResetAccessFailedCountAsync(utilizador, ct);
        await bloqueio.SetLockoutEndDateAsync(utilizador, null, ct);
        utilizador.MudarPalavraPasse = false;
        var resultado = await utilizadores.ResetPasswordAsync(utilizador, pedido.Token, pedido.PalavraPasse);
        if (!resultado.Succeeded)
        {
            // Sem isto, o evento e o utilizador desbloqueado em memória iam na gravação seguinte do pedido.
            contexto.ChangeTracker.Clear();
            if (resultado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
            {
                return TypedResults.Problem("A conta foi alterada entretanto. Tente de novo.", statusCode: StatusCodes.Status409Conflict);
            }

            return resultado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken))
                ? invalido
                : TypedResults.Problem(string.Join(' ', resultado.Errors.Select(e => e.Description)), statusCode: StatusCodes.Status400BadRequest);
        }

        fila.Avisar(utilizador, e => ModelosEmail.PalavraPasseMudada(e, utilizador.Nome));
        return TypedResults.NoContent();
    }

    private static async Task<IResult> ConfirmarEmailAsync(PedidoConfirmarEmail pedido, UserManager<Utilizador> utilizadores)
    {
        // Sempre a mesma resposta, para não dizer se o utilizador existe.
        var invalido = TypedResults.Problem("O link de confirmação é inválido ou expirou.", statusCode: StatusCodes.Status400BadRequest);
        if (string.IsNullOrEmpty(pedido.Token)
            || await utilizadores.FindByIdAsync(pedido.UtilizadorId.ToString()) is not { Activo: true } utilizador)
        {
            return invalido;
        }

        var resultado = await utilizadores.ConfirmEmailAsync(utilizador, pedido.Token);
        if (resultado.Succeeded)
        {
            return TypedResults.NoContent();
        }

        return resultado.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure))
            ? TypedResults.Problem("A conta foi alterada entretanto. Tente de novo.", statusCode: StatusCodes.Status409Conflict)
            : invalido;
    }

    private static async Task<IResult> EntrarAsync(
        PedidoEntrar pedido,
        UserManager<Utilizador> utilizadores,
        SignInManager<Utilizador> sessoes,
        IPasswordHasher<Utilizador> hasher,
        LimitesPedidos limites,
        HttpContext contexto)
    {
        if (string.IsNullOrEmpty(pedido.Email) || string.IsNullOrEmpty(pedido.PalavraPasse))
        {
            return TypedResults.Problem("Indique o email e a palavra-passe.", statusCode: StatusCodes.Status400BadRequest);
        }

        // A reserva antes de verificar impede ultrapassar o limite em pedidos simultâneos; só as falhas a contam.
        using var reserva = limites.FalhasEntrada.Reservar(ChaveIp.De(contexto.Connection.RemoteIpAddress), out var esperar);
        if (reserva is null)
        {
            return LimitesPedidos.Recusar(contexto, esperar);
        }

        // Um email impossível de pesquisar (normalizador recusa-o ou tem '\0') conta como inexistente.
        var utilizador = PodePesquisar(utilizadores, pedido.Email)
            ? await utilizadores.FindByEmailAsync(pedido.Email)
            : null;
        if (utilizador is null
            || !utilizador.Activo
            || !await utilizadores.HasPasswordAsync(utilizador)
            || await utilizadores.IsLockedOutAsync(utilizador))
        {
            _hashIsco ??= hasher.HashPassword(Isco, "isco-sem-significado");
            hasher.VerifyHashedPassword(Isco, _hashIsco, pedido.PalavraPasse);
            reserva.Contar();
            return Recusar(MensagemGenerica);
        }

        sessoes.AuthenticationScheme = IdentityConstants.BearerScheme;
        var resultado = await sessoes.PasswordSignInAsync(utilizador, pedido.PalavraPasse, isPersistent: false, lockoutOnFailure: true);

        // O handler bearer já escreveu a resposta de sucesso; qualquer outro resultado (incluindo bloqueio por corrida) responde a genérica.
        if (resultado.Succeeded)
        {
            return TypedResults.Empty;
        }

        reserva.Contar();
        return Recusar(MensagemGenerica);
    }

    private static ITimeLimitedDataProtector ProtectorEntrada(IDataProtectionProvider protecao) =>
        protecao.CreateProtector(PropositoEntradaChaveAcesso).ToTimeLimitedDataProtector();

    private static IResult NonceExterno(OpcoesIdentidade opcoes, IDataProtectionProvider protecao) =>
        opcoes.FornecedoresActivos.Count == 0
            ? TypedResults.Problem(ExigenciaFormaEntrada.Mensagem, statusCode: StatusCodes.Status404NotFound)
            : TypedResults.Ok(new RespostaNonceExterno(ValidadorTokensExternos.EmitirNonce(protecao)));

    private static async Task<IResult> OpcoesChaveAcessoAsync(IPasskeyHandler<Utilizador> passkeys, IDataProtectionProvider protecao, HttpContext http)
    {
        var resultado = await passkeys.MakeRequestOptionsAsync(null, http);
        var estado = ProtectorEntrada(protecao).Protect(resultado.AssertionState ?? throw new InvalidOperationException("O handler não devolveu o estado."), TimeSpan.FromMinutes(5));
        using var opcoes = JsonDocument.Parse(resultado.RequestOptionsJson);
        return TypedResults.Ok(new RespostaOpcoesChaveAcesso(opcoes.RootElement.Clone(), estado));
    }

    /// <summary>Regra do contador (secção 6 da especificação): sobe, ou fica em zero se a chave nunca o usou.</summary>
    internal static bool ContadorAceite(uint novo, long guardado) => (novo == 0 && guardado == 0) || novo > guardado;

    private static async Task<IResult> EntrarChaveAcessoAsync(
        PedidoEntrarChaveAcesso pedido,
        SiGestaoDbContext contexto,
        SignInManager<Utilizador> sessoes,
        IPasskeyHandler<Utilizador> passkeys,
        IDataProtectionProvider protecao,
        RegistoUsoUnico usados,
        LimitesPedidos limites,
        TimeProvider relogio,
        ILoggerFactory logs,
        HttpContext http,
        CancellationToken ct)
    {
        if (pedido.Credencial.ValueKind != JsonValueKind.Object || string.IsNullOrEmpty(pedido.Estado))
        {
            return TypedResults.Problem("Indique a credencial e o estado.", statusCode: StatusCodes.Status400BadRequest);
        }

        using var reserva = limites.FalhasEntrada.Reservar(ChaveIp.De(http.Connection.RemoteIpAddress), out var esperar);
        if (reserva is null)
        {
            return LimitesPedidos.Recusar(http, esperar);
        }

        // Toda a falha conta e responde o mesmo, sem o motivo; a categoria fica só no log.
        var (utilizador, falha) = await ValidarAsync(pedido, contexto, sessoes, passkeys, protecao, usados, relogio, http, ct);
        if (utilizador is null)
        {
            reserva.Contar();
            var log = logs.CreateLogger(typeof(AutenticacaoEndpoints));
            RegistarFalha(log, falha == FalhaOrigem ? LogLevel.Warning : LogLevel.Information, falha!);
            return Recusar(ChavesAcessoEndpoints.MensagemNaoAceite);
        }

        return TypedResults.SignIn(await sessoes.CreateUserPrincipalAsync(utilizador), authenticationScheme: IdentityConstants.BearerScheme);
    }

    [LoggerMessage(Message = "Entrada com chave de acesso recusada: {Categoria}.")]
    private static partial void RegistarFalha(ILogger logger, LogLevel nivel, string categoria);

    private static async Task<(Utilizador? Utilizador, string? Falha)> ValidarAsync(
        PedidoEntrarChaveAcesso pedido,
        SiGestaoDbContext contexto,
        SignInManager<Utilizador> sessoes,
        IPasskeyHandler<Utilizador> passkeys,
        IDataProtectionProvider protecao,
        RegistoUsoUnico usados,
        TimeProvider relogio,
        HttpContext http,
        CancellationToken ct)
    {
        if (!CredencialBemFormada(pedido.Credencial))
        {
            return (null, "credencial mal formada");
        }

        string estado;
        DateTimeOffset validoAte;
        try
        {
            estado = ProtectorEntrada(protecao).Unprotect(pedido.Estado, out validoAte);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            return (null, "estado inválido");
        }

        PasskeyAssertionResult<Utilizador> resultado;
        try
        {
            resultado = await passkeys.PerformAssertionAsync(new PasskeyAssertionContext
            {
                HttpContext = http,
                CredentialJson = pedido.Credencial.GetRawText(),
                AssertionState = estado,
            });
        }
        catch (Exception e) when (e is ArgumentException or FormatException or JsonException or CryptographicException)
        {
            return (null, "asserção recusada");
        }

        // O estado só se gasta com uma asserção válida, para que só estas ocupem o registo.
        if (!resultado.Succeeded)
        {
            return (null, http.Items.ContainsKey(OrigemRecusada) ? FalhaOrigem : "asserção recusada");
        }

        if (!usados.TentarUsar(RegistoUsoUnico.PrefixoEntradaChaveAcesso, estado, validoAte))
        {
            return (null, "estado já usado");
        }

        if (!await sessoes.CanSignInAsync(resultado.User))
        {
            return (null, "conta que não pode entrar");
        }

        // Lida com tracking depois do handler: a Versao fecha a corrida entre asserções simultâneas.
        var chave = await ChaveAcesso.ProcurarPorCredencial(contexto.Set<ChaveAcesso>().AsTracking(), resultado.Passkey.CredentialId)
            .FirstOrDefaultAsync(c => c.UtilizadorId == resultado.User.Id, ct);
        if (chave is null)
        {
            return (null, "corrida");
        }

        if (!ContadorAceite(resultado.Passkey.SignCount, chave.Contador))
        {
            return (null, "contador que não sobe");
        }

        chave.Contador = resultado.Passkey.SignCount;
        chave.ComCopia = resultado.Passkey.IsBackedUp;
        chave.UtilizadorVerificado = resultado.Passkey.IsUserVerified;
        chave.UltimaUtilizacaoEm = relogio.GetUtcNow().UtcDateTime;
        try
        {
            await contexto.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return (null, "corrida");
        }

        return (resultado.User, null);
    }

    /// <summary>Forma da credencial: rawId base64url de 1 a 1024 bytes e a resposta com os três campos base64url.</summary>
    private static bool CredencialBemFormada(JsonElement credencial)
    {
        static bool Base64UrlValido(JsonElement e, string nome, out int bytes)
        {
            bytes = 0;
            return e.TryGetProperty(nome, out var v)
                && v.ValueKind == JsonValueKind.String
                && System.Buffers.Text.Base64Url.IsValid(v.GetString(), out bytes);
        }

        return Base64UrlValido(credencial, "rawId", out var tamanho)
            && tamanho is >= 1 and <= 1024
            && credencial.TryGetProperty("response", out var resposta)
            && resposta.ValueKind == JsonValueKind.Object
            && Base64UrlValido(resposta, "clientDataJSON", out _)
            && Base64UrlValido(resposta, "authenticatorData", out _)
            && Base64UrlValido(resposta, "signature", out _);
    }

    internal static bool PodePesquisar(UserManager<Utilizador> utilizadores, string email)
    {
        try
        {
            return !email.Contains('\0') && utilizadores.NormalizeEmail(email) is not null;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static async Task<IResult> RenovarAsync(
        PedidoRenovar pedido,
        SignInManager<Utilizador> sessoes,
        IOptionsMonitor<BearerTokenOptions> opcoes,
        TimeProvider relogio)
    {
        if (string.IsNullOrEmpty(pedido.TokenRenovacao))
        {
            return TypedResults.Problem("Indique o token de renovação.", statusCode: StatusCodes.Status400BadRequest);
        }

        var bilhete = opcoes.Get(IdentityConstants.BearerScheme).RefreshTokenProtector.Unprotect(pedido.TokenRenovacao);
        if (bilhete?.Properties.ExpiresUtc is not { } expira || relogio.GetUtcNow() >= expira)
        {
            return Recusar(MensagemRenovacao);
        }

        if (await sessoes.ValidateSecurityStampAsync(bilhete.Principal) is not { } utilizador
            || !await sessoes.CanSignInAsync(utilizador))
        {
            return Recusar(MensagemRenovacao);
        }

        // A renovação não refresca o momento de entrada.
        var novo = await sessoes.CreateUserPrincipalAsync(utilizador);
        FabricaPrincipaisUtilizador.CopiarMomento(bilhete.Principal, novo);
        return TypedResults.SignIn(novo, authenticationScheme: IdentityConstants.BearerScheme);
    }

    private static ProblemHttpResult Recusar(string mensagem) =>
        TypedResults.Problem(mensagem, statusCode: StatusCodes.Status401Unauthorized);
}
