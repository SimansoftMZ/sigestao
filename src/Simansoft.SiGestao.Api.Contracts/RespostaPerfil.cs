namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Perfil, nas respostas de <c>/v1/seguranca/perfis</c>.</summary>
/// <param name="Id">Identificador do perfil.</param>
/// <param name="Nome">Nome do perfil.</param>
/// <param name="Administrador">Indica se é o perfil Administrador, que tem todas as permissões.</param>
/// <param name="Permissoes">Códigos das permissões, por ordem ordinal; no Administrador, todo o catálogo.</param>
/// <param name="Versao">Versão do perfil.</param>
public sealed record RespostaPerfil(Guid Id, string Nome, bool Administrador, IReadOnlyList<string> Permissoes, int Versao);
