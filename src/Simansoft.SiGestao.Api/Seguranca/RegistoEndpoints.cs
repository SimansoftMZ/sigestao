using System.Security.Cryptography;

using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Registo público em dois passos: o link por email e a conclusão, que cria a conta, a empresa e o acesso.</summary>
internal static class RegistoEndpoints
{
    /// <summary>Propósito do token do link do registo.</summary>
    internal const string PropositoToken = "Simansoft.SiGestao.Registo";

    private const string MensagemContaExistente = "Já existe uma conta com este email: entre, ou recupere a palavra-passe.";

    public static void MapRegisto(this RouteGroupBuilder v1)
    {
        var grupo = v1.MapGroup("/seguranca/registo").AllowAnonymous().WithTags("Segurança — Registo");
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
            .WithDescription("Com o token do link, cria numa transacção a conta (já confirmada), a empresa, o perfil Administrador e o acesso, e devolve os tokens. No máximo 5 registos concluídos por IP e por dia, por omissão (Identidade:RegistosPorIpPorDia).")
            .Produces<AccessTokenResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .RequireRateLimiting(LimitesPedidos.Publico);
    }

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
        IDataProtectionProvider protecao,
        SignInManager<Utilizador> sessoes,
        LimitesPedidos limites,
        HttpContext http,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(pedido.Token))
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique o token.");
        }

        string email;
        try
        {
            email = protecao.CreateProtector(PropositoToken).ToTimeLimitedDataProtector().Unprotect(pedido.Token);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            return Recusar(StatusCodes.Status400BadRequest, "O link de registo é inválido ou expirou.");
        }

        if (string.IsNullOrEmpty(pedido.Nome) || string.IsNullOrEmpty(pedido.PalavraPasse)
            || pedido.NomeEmpresa is null || pedido.Pais is null || pedido.NumeroFiscal is null || pedido.Fuso is null)
        {
            return Recusar(StatusCodes.Status400BadRequest, "Indique o nome, a palavra-passe e os dados da empresa (nome, país, número fiscal e fuso).");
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
                    nova = new Utilizador(pedido.Nome, email) { EmailConfirmado = true };
                }
                catch (ArgumentException e)
                {
                    return (Guid.Empty, Recusar(StatusCodes.Status400BadRequest, Recusa.Mensagem(e)));
                }

                var criacao = await ambito.GetRequiredService<UserManager<Utilizador>>().CreateAsync(nova, pedido.PalavraPasse);
                if (!criacao.Succeeded)
                {
                    return (Guid.Empty, UtilizadoresEndpoints.RecusarCriacao(criacao, MensagemContaExistente));
                }

                criada = nova;
                return (nova.Id, null);
            },
            // Depois do rollback a conta deste pedido já não existe: só a corrida real a torna verdadeira.
            (contextoA, ct2) => contextoA.Set<Utilizador>().AsNoTracking().AnyAsync(u => u.EmailNormalizado == normalizado, ct2),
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
