namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido de registo público: <c>POST /v1/seguranca/registo</c>.</summary>
/// <param name="Email">Email a registar.</param>
public sealed record PedidoRegisto(string Email);
