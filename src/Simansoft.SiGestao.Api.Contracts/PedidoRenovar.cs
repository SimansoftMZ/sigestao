namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido de renovação da sessão: <c>POST /v1/seguranca/autenticacao/renovar</c>.</summary>
/// <param name="TokenRenovacao">Token de renovação recebido na entrada ou na renovação anterior.</param>
public sealed record PedidoRenovar(string TokenRenovacao);
