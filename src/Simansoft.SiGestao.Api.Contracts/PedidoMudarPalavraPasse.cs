namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido de mudança da palavra-passe do próprio: <c>POST /v1/seguranca/eu/palavra-passe</c>.</summary>
/// <param name="PalavraPasseActual">Palavra-passe actual.</param>
/// <param name="PalavraPasseNova">Palavra-passe nova.</param>
public sealed record PedidoMudarPalavraPasse(string? PalavraPasseActual, string PalavraPasseNova);
