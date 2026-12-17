using System.Text.Json.Serialization;

namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido para convidar um email para a empresa actual: <c>POST /v1/seguranca/convites</c>.</summary>
/// <param name="Email">Email convidado.</param>
/// <param name="PerfilId">Perfil do convite.</param>
public sealed record PedidoConvidar(string Email, [property: JsonRequired] Guid PerfilId);
