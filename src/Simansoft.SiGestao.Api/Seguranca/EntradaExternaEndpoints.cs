using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Externos;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Entrar com um ID token de um fornecedor externo: pelo login associado, ou associando-o a uma conta com o email confirmado quando o fornecedor garante o email (regra P6).</summary>
internal static class EntradaExternaEndpoints
{
    private const int MaximoNome = 200;

    internal const string MensagemNaoAssociada = "Esta conta externa não está associada. Entre de outra forma e associe-a, ou registe-se.";

    internal static async Task<IResult> EntrarAsync(
        PedidoEntrarExterno pedido,
        SiGestaoDbContext contexto,
        UserManager<Utilizador> utilizadores,
        SignInManager<Utilizador> sessoes,
        ValidadorTokensExternos validador,
        OpcoesIdentidade opcoes,
        FilaEmail fila,
        LimitesPedidos limites,
        IDataProtectionProvider protecao,
        TimeProvider relogio,
        HttpContext http,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(pedido.Fornecedor) || string.IsNullOrEmpty(pedido.Token) || string.IsNullOrEmpty(pedido.Nonce)
            || pedido.Nome?.Length > MaximoNome
            || pedido.Token.Length > LoginsExternosEndpoints.MaximoToken || pedido.Nonce.Length > LoginsExternosEndpoints.MaximoNonce
            || !ValidadorTokensExternos.TentarFornecedor(pedido.Fornecedor, out var forma) || forma == FormaEntrada.ChaveAcesso)
        {
            return Recusar(StatusCodes.Status400BadRequest, LoginsExternosEndpoints.MensagemCampos);
        }

        if (!opcoes.Activa(forma))
        {
            return Recusar(StatusCodes.Status404NotFound, ExigenciaFormaEntrada.Mensagem);
        }

        using var reserva = limites.FalhasEntrada.Reservar(ChaveIp.De(http.Connection.RemoteIpAddress), out var esperar);
        if (reserva is null)
        {
            return LimitesPedidos.Recusar(http, esperar);
        }

        IdentidadeExterna? validada;
        try
        {
            validada = await validador.ValidarAsync(forma, pedido.Token, pedido.Nonce, ct);
        }
        catch (FornecedorIndisponivelException)
        {
            // Sem contar: uma falha do fornecedor não gasta as tentativas do IP.
            return Recusar(StatusCodes.Status503ServiceUnavailable, LoginsExternosEndpoints.MensagemIndisponivel);
        }

        if (validada is not { } identidade)
        {
            reserva.Contar();
            return Recusar(StatusCodes.Status401Unauthorized, LoginsExternosEndpoints.MensagemRecusado);
        }

        Utilizador? entrou;
        bool registar;
        try
        {
            (entrou, registar) = await EntrarOuAssociarAsync(identidade, contexto, utilizadores, sessoes, opcoes, fila, relogio, ct);
        }
        catch (ArgumentException)
        {
            // O validador aceita, por exemplo, um sub com substituto UTF-16 isolado que o Core recusa.
            reserva.Contar();
            return Recusar(StatusCodes.Status401Unauthorized, LoginsExternosEndpoints.MensagemRecusado);
        }
        catch (Exception e) when (e is DbUpdateException or InvalidOperationException or CorridaException)
        {
            // Corrida: limpa o tracker (#157). A concorrência (Versao) é sempre corrida; outra falha de gravação sem o par, activo ou removido, segue.
            contexto.ChangeTracker.Clear();
            if (e is not (CorridaException or DbUpdateConcurrencyException) && !await LoginExterno.ProcurarPorChave(contexto.Set<LoginExterno>().AsNoTracking(), identidade.Fornecedor, identidade.Chave).AnyAsync(ct))
            {
                throw;
            }

            return Recusar(StatusCodes.Status409Conflict, EuEndpoints.MensagemConflito);
        }

        if (registar)
        {
            // Sem escrita e sem contar: o registo só se conclui com o token.
            return TypedResults.Accepted((string?)null, new RespostaRegistoExterno(RegistoEndpoints.EmitirTokenExterno(protecao, identidade, pedido.Nome), identidade.Email!, pedido.Nome));
        }

        if (entrou is null)
        {
            reserva.Contar();
            return Recusar(StatusCodes.Status401Unauthorized, MensagemNaoAssociada);
        }

        return TypedResults.SignIn(await sessoes.CreateUserPrincipalAsync(entrou), authenticationScheme: IdentityConstants.BearerScheme);
    }

    private static async Task<(Utilizador? Entrou, bool Registar)> EntrarOuAssociarAsync(
        IdentidadeExterna identidade,
        SiGestaoDbContext contexto,
        UserManager<Utilizador> utilizadores,
        SignInManager<Utilizador> sessoes,
        OpcoesIdentidade opcoes,
        FilaEmail fila,
        TimeProvider relogio,
        CancellationToken ct)
    {
        // Com tracking e incluindo removidos: a Versao fecha a corrida com a remoção, e um login removido não se reganha aqui.
        var login = await LoginExterno.ProcurarPorChave(contexto.Set<LoginExterno>().AsTracking(), identidade.Fornecedor, identidade.Chave).FirstOrDefaultAsync(ct);
        if (login is not null)
        {
            if (login.RemovidoEm is not null
                || await utilizadores.FindByIdAsync(login.UtilizadorId.ToString()) is not { } dono
                || !await sessoes.CanSignInAsync(dono))
            {
                return (null, false);
            }

            login.UltimaUtilizacaoEm = relogio.GetUtcNow().UtcDateTime;
            await contexto.SaveChangesAsync(ct);
            return (dono, false);
        }

        if (!identidade.EmailGarantido
            || identidade.Email is not { } email
            || !AutenticacaoEndpoints.PodePesquisar(utilizadores, email))
        {
            return (null, false);
        }

        var existente = await utilizadores.FindByEmailAsync(email);
        if (existente is null)
        {
            // Caso 4: sem conta nem par (um removido já saiu acima).
            return (null, opcoes.AutoRegisto);
        }

        if (existente is not { EmailConfirmado: true } utilizador || !await sessoes.CanSignInAsync(utilizador))
        {
            return (null, false);
        }

        var resultado = await utilizadores.AddLoginAsync(utilizador, new InformacaoLoginExterno(identidade.Fornecedor, identidade.Chave, identidade.Email, podeReactivar: false));
        if (!resultado.Succeeded)
        {
            // Par gravado ou conta alterada entretanto é uma corrida; outro erro, conta não associada.
            return resultado.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.ConcurrencyFailure) or nameof(IdentityErrorDescriber.LoginAlreadyAssociated))
                ? throw new CorridaException()
                : (null, false);
        }

        fila.Avisar(utilizador, e => ModelosEmail.FormaEntradaAssociada(e, utilizador.Nome, identidade.Fornecedor));
        return (utilizador, false);
    }

    private sealed class CorridaException : Exception;

    private static ProblemHttpResult Recusar(int estado, string detalhe) => TypedResults.Problem(detalhe, statusCode: estado);
}
