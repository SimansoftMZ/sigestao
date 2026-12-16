namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido de redefinição da palavra-passe de um utilizador: <c>PUT /v1/seguranca/utilizadores/{id}/palavra-passe</c> e <c>PUT /v1/seguranca/acessos/{id}/palavra-passe</c>.</summary>
/// <param name="PalavraPasse">Palavra-passe temporária nova.</param>
public sealed record PedidoRedefinirPalavraPasse(string PalavraPasse);
