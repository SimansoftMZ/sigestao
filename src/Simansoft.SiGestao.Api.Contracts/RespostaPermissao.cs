namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Permissão do catálogo, nas respostas de <c>GET /v1/seguranca/permissoes</c>.</summary>
/// <param name="Codigo">Código da permissão, da forma <c>Area.Accao</c>.</param>
/// <param name="Descricao">Descrição para mostrar ao utilizador.</param>
public sealed record RespostaPermissao(string Codigo, string Descricao);
