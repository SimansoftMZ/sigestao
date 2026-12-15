using System.Text.Json.Serialization;

namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido de alteração de um utilizador: <c>PUT /v1/seguranca/utilizadores/{id}</c>.</summary>
/// <param name="Nome">Novo nome.</param>
/// <param name="Activo">Indica se o utilizador pode entrar.</param>
/// <param name="AdministradorInstalacao">Indica se administra a instalação.</param>
/// <param name="Versao">Versão do utilizador que o cliente leu.</param>
public sealed record PedidoAlterarUtilizador(
    string Nome,
    [property: JsonRequired] bool Activo,
    [property: JsonRequired] bool AdministradorInstalacao,
    [property: JsonRequired] int Versao);
