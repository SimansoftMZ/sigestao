using System.Text.Json.Serialization;

namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido de alteração de um perfil: <c>PUT /v1/seguranca/perfis/{id}</c>.</summary>
/// <param name="Nome">Novo nome do perfil.</param>
/// <param name="Permissoes">Códigos das permissões que o perfil passa a ter.</param>
/// <param name="Versao">Versão do perfil que o cliente leu.</param>
public sealed record PedidoAlterarPerfil(string Nome, IReadOnlyList<string> Permissoes, [property: JsonRequired] int Versao);
