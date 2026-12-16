using System.Text.Json.Serialization;

namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido para dar a um utilizador acesso à empresa actual: <c>POST /v1/seguranca/acessos</c>.</summary>
/// <param name="Email">Email do utilizador que recebe o acesso.</param>
/// <param name="PerfilId">Perfil do acesso.</param>
public sealed record PedidoDarAcesso(string Email, [property: JsonRequired] Guid PerfilId);
