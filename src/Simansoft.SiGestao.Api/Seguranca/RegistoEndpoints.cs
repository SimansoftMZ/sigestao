using System.Security.Cryptography;
using System.Text.Json;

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
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Registo público em dois passos: o link por email e a conclusão, que cria a conta, a empresa e o acesso.</summary>
internal static class RegistoEndpoints
{
    /// <summary>Propósito do token do link do registo.</summary>
    internal const string PropositoToken = "Simansoft.SiGestao.Registo";

    /// <summary>Propósito do token de registo emitido pela entrada com um fornecedor; distinto do do email, para um nunca abrir o outro.</summary>
    internal const string PropositoTokenExterno = "Simansoft.SiGestao.RegistoExterno";

    internal const string MensagemLoginExistente = "Esta conta externa já foi associada a uma conta. Entre de outra forma.";

    private const string MensagemContaExistente = "Já existe uma conta com este email: entre, ou recupere a palavra-passe.";

    public static void MapRegisto(this RouteGroupBuilder v1)
    {
        var grupo = v1.MapGroup("/seguranca/registo").AllowAnonymous().WithTags("Segurança — Registo").WithMetadata(LimiteCorpo.Instancia);
        grupo.MapPost(string.Empty, PedirAsync)
            .WithSummary("Pedir o registo")
            .WithDescription("Envia o link para concluir o registo ou, se o email já tem conta, um aviso; responde sempre 202, para não revelar que contas existem. No máximo 3 por hora por email.")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(LimitesPedidos.Publico)
            .ComCaptcha()
            .ExigeEnvioEmail();
        grupo.MapPost("/concluir", ConcluirAsync)
            .WithSummary("Concluir o registo")
            .WithDescription("Com o token do link (exige palavra-passe) ou o do registo com um fornecedor (sem palavra-passe; cria também o login externo, e responde 404 se o fornecedor foi desligado), cria numa transacção a conta (já confirmada), a empresa, o perfil Administrador e o acesso, e devolve os tokens. No máximo 5 registos concluídos por IP e por dia, por omissão (Identidade:RegistosPorIpPorDia).")
            .Produces<AccessTokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(LimitesPedidos.Publico);
    }

    /// <summary>Token de 24 horas com que a entrada externa, sem conta para o email, deixa concluir o registo.</summary>
    internal static string EmitirTokenExterno(IDataProtectionProvider protecao, IdentidadeExterna identidade, string? nome) =>
        protecao.CreateProtector(PropositoTokenExterno).ToTimeLimitedDataProtector().Protect(
            JsonSerializer.Serialize(new DadosRegistoExterno(identidade.Email!, identidade.Fornecedor, identidade.Chave, nome), ApiJsonContext.Default.DadosRegistoExterno),
            TimeSpan.FromHours(24));

    private static async Task<IResult> PedirAsync(PedidoRegisto pedido, UserManager<Utilizador> utilizadores, LimitesPedidos limites, FilaEmail fila, OpcoesEmail opcoes, IDataProtectionProvider protecao, HttpContext http)
    {
        if (string.IsNullOrEmpty(pedido.Email))
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique o email.");
        }

        if (!AutenticacaoEndpoints.PodePesquisar(utilizadores, pedido.Email))
        {
            return Recusar(StatusCodes.Status400BadRequest, "O email é inválido.");
        }

        // Antes de procurar, e também para emails com conta: o 429 não revela nada. O mesmo contador do recuperar.
        if (!limites.TentarEnvioPublico($"email:{utilizadores.NormalizeEmail(pedido.Email)}", out var esperar))
        {
            return LimitesPedidos.Recusar(http, esperar);
        }

        if (await utilizadores.FindByEmailAsync(pedido.Email) is { Email: { } email } conta)
        {
            fila.Enfileirar(ModelosEmail.ContaExistente(email, conta.Nome));
        }
        else
        {
            var token = protecao.CreateProtector(PropositoToken).ToTimeLimitedDataProtector().Protect(pedido.Email, TimeSpan.FromHours(24));
            fila.Enfileirar(ModelosEmail.Registo(pedido.Email, ModelosEmail.Link(opcoes, "/registo/concluir", ("token", token))));
        }

        return TypedResults.Accepted((string?)null);
    }

    private static async Task<IResult> ConcluirAsync(
        PedidoConcluirRegisto pedido,
        SiGestaoDbContext contexto,
        IServiceScopeFactory ambitos,
        [FromServices] ContextoAuditoria auditoria,
        IDataProtectionProvider protecao,
        SignInManager<Utilizador> sessoes,
        OpcoesIdentidade opcoes,
        LimitesPedidos limites,
        TimeProvider relogio,
        HttpContext http,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(pedido.Token))
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique o token.");
        }

        string email;
        string? nome = pedido.Nome;
        DadosRegistoExterno? externo = null;
        try
        {
            email = protecao.CreateProtector(PropositoToken).ToTimeLimitedDataProtector().Unprotect(pedido.Token);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            try
            {
                externo = JsonSerializer.Deserialize(protecao.CreateProtector(PropositoTokenExterno).ToTimeLimitedDataProtector().Unprotect(pedido.Token), ApiJsonContext.Default.DadosRegistoExterno);
            }
            catch (Exception e2) when (e2 is CryptographicException or FormatException or JsonException)
            {
            }

            // O Facebook nunca regista: um token forjado fecha-se como inválido.
            if (externo is null || externo.Fornecedor == nameof(FormaEntrada.Facebook))
            {
                return Recusar(StatusCodes.Status400BadRequest, "O link de registo é inválido ou expirou.");
            }

            email = externo.Email;
            if (!string.IsNullOrEmpty(pedido.PalavraPasse))
            {
                return Recusar(StatusCodes.Status400BadRequest, "O registo com um fornecedor não leva palavra-passe.");
            }

            nome = string.IsNullOrEmpty(nome) ? externo.Nome : nome;
        }

        if (string.IsNullOrEmpty(nome) || (externo is null && string.IsNullOrEmpty(pedido.PalavraPasse))
            || pedido.NomeEmpresa is null || pedido.Pais is null || pedido.NumeroFiscal is null || pedido.Fuso is null)
        {
            return Recusar(StatusCodes.Status400BadRequest, externo is null
                ? "Indique o nome, a palavra-passe e os dados da empresa (nome, país, número fiscal e fuso)."
                : "Indique o nome e os dados da empresa (nome, país, número fiscal e fuso).");
        }

        // A conta nasceria sem forma de entrar se o fornecedor foi desligado entretanto.
        if (externo is not null && (!ValidadorTokensExternos.TentarFornecedor(externo.Fornecedor, out var forma) || !opcoes.Activa(forma)))
        {
            return Recusar(StatusCodes.Status404NotFound, ExigenciaFormaEntrada.Mensagem);
        }

        // Reserva antes de criar, para pedidos simultâneos não passarem o limite; só os sucessos contam.
        using var reserva = limites.RegistosConcluidos.Reservar(ChaveIp.De(http.Connection.RemoteIpAddress), out var esperar);
        if (reserva is null)
        {
            return LimitesPedidos.Recusar(http, esperar);
        }

        var normalizado = Utilizador.NormalizarEmail(email);
        Utilizador? criada = null;
        var resultado = await EmpresasEndpoints.CriarEmpresaAsync(
            contexto,
            ambitos,
            auditoria,
            pedido.NomeEmpresa,
            pedido.Pais,
            pedido.NumeroFiscal,
            pedido.Fuso,
            async (ambito, ct2) =>
            {
                criada = null;
                Utilizador nova;
                try
                {
                    nova = new Utilizador(nome, email) { EmailConfirmado = true };
                }
                catch (ArgumentException e)
                {
                    return (Guid.Empty, Recusar(StatusCodes.Status400BadRequest, Recusa.Mensagem(e)));
                }

                if (externo is not null)
                {
                    // Incluindo removidos: um login removido nunca se reactiva aqui.
                    var contextoA = ambito.GetRequiredService<SiGestaoDbContext>();
                    if (await LoginExterno.ProcurarPorChave(contextoA.Set<LoginExterno>().AsNoTracking(), externo.Fornecedor, externo.Chave).AnyAsync(ct2))
                    {
                        return (Guid.Empty, Recusar(StatusCodes.Status409Conflict, MensagemLoginExistente));
                    }
                }

                var utilizadores = ambito.GetRequiredService<UserManager<Utilizador>>();
                var criacao = externo is null ? await utilizadores.CreateAsync(nova, pedido.PalavraPasse!) : await utilizadores.CreateAsync(nova);
                if (!criacao.Succeeded)
                {
                    return (Guid.Empty, UtilizadoresEndpoints.RecusarCriacao(criacao, MensagemContaExistente));
                }

                if (externo is not null)
                {
                    var contextoA = ambito.GetRequiredService<SiGestaoDbContext>();
                    contextoA.Add(new LoginExterno(nova.Id, externo.Fornecedor, externo.Chave, externo.Email, relogio.GetUtcNow().UtcDateTime));
                    await contextoA.SaveChangesAsync(ct2);
                }

                criada = nova;
                return (nova.Id, null);
            },
            // Depois do rollback a conta deste pedido já não existe: só a corrida real a torna verdadeira.
            async (contextoA, ct2) =>
            {
                if (await contextoA.Set<Utilizador>().AsNoTracking().AnyAsync(u => u.EmailNormalizado == normalizado, ct2))
                {
                    return Recusar(StatusCodes.Status409Conflict, MensagemContaExistente);
                }

                return externo is not null && await LoginExterno.ProcurarPorChave(contextoA.Set<LoginExterno>().AsNoTracking(), externo.Fornecedor, externo.Chave).AnyAsync(ct2)
                    ? Recusar(StatusCodes.Status409Conflict, MensagemLoginExistente)
                    : null;
            },
            ct);
        if (criada is null || resultado is not IStatusCodeHttpResult { StatusCode: < 400 })
        {
            return resultado;
        }

        reserva.Contar();
        return TypedResults.SignIn(await sessoes.CreateUserPrincipalAsync(criada), authenticationScheme: IdentityConstants.BearerScheme);
    }

    private static ProblemHttpResult Recusar(int estado, string detalhe) => TypedResults.Problem(detalhe, statusCode: estado);
}

/// <summary>Conteúdo do token de registo do fornecedor (protegido, nunca em claro).</summary>
internal sealed record DadosRegistoExterno(string Email, string Fornecedor, string Chave, string? Nome);
