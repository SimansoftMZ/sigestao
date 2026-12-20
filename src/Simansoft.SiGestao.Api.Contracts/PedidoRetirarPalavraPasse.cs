namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido de retirada da palavra-passe do próprio: <c>DELETE /v1/seguranca/eu/palavra-passe</c>.</summary>
/// <param name="PalavraPasseActual">Palavra-passe actual.</param>
public sealed record PedidoRetirarPalavraPasse(string? PalavraPasseActual);
