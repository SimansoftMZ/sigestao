namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Define a nova palavra-passe com o link recebido: <c>POST /v1/seguranca/autenticacao/redefinir</c>.</summary>
/// <param name="UtilizadorId">Identificador do utilizador, tal como vem no link.</param>
/// <param name="Token">Token do link.</param>
/// <param name="PalavraPasse">Palavra-passe nova.</param>
public sealed record PedidoConcluirRecuperacao(Guid UtilizadorId, string Token, string PalavraPasse);
