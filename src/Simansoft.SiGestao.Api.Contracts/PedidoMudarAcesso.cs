using System.Text.Json.Serialization;

namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido para mudar o perfil de um acesso: <c>PUT /v1/seguranca/acessos/{id}</c>.</summary>
/// <param name="PerfilId">Novo perfil.</param>
/// <param name="Versao">Versão do acesso que o cliente leu.</param>
public sealed record PedidoMudarAcesso([property: JsonRequired] Guid PerfilId, [property: JsonRequired] int Versao);
