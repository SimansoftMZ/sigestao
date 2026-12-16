namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Pedido de criação de um perfil: <c>POST /v1/seguranca/perfis</c>.</summary>
/// <param name="Nome">Nome do perfil (1 a 100 caracteres, sem espaços no início nem no fim).</param>
/// <param name="Permissoes">Códigos das permissões, do catálogo e sem repetidos; pode ser vazio.</param>
public sealed record PedidoCriarPerfil(string Nome, IReadOnlyList<string> Permissoes);
