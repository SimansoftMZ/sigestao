namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido de entrada: <c>POST /v1/seguranca/autenticacao/entrar</c>.</summary>
/// <param name="Email">Email do utilizador.</param>
/// <param name="PalavraPasse">Palavra-passe do utilizador.</param>
public sealed record PedidoEntrar(string Email, string PalavraPasse);
