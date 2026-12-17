namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Confirmação do email com o link recebido: <c>POST /v1/seguranca/autenticacao/confirmar-email</c>.</summary>
/// <param name="UtilizadorId">Identificador do utilizador, tal como vem no link.</param>
/// <param name="Token">Token do link.</param>
public sealed record PedidoConfirmarEmail(Guid UtilizadorId, string Token);
