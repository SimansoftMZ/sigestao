namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido do link de recuperação da palavra-passe: <c>POST /v1/seguranca/autenticacao/recuperar</c>.</summary>
/// <param name="Email">Email da conta.</param>
public sealed record PedidoRecuperarPalavraPasse(string Email);
