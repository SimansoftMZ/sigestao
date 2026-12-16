namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Acesso de um utilizador à empresa actual.</summary>
/// <param name="Id">Identificador do acesso.</param>
/// <param name="UtilizadorId">Identificador do utilizador.</param>
/// <param name="Nome">Nome do utilizador.</param>
/// <param name="Email">Email do utilizador.</param>
/// <param name="PerfilId">Identificador do perfil.</param>
/// <param name="Perfil">Nome do perfil.</param>
/// <param name="Administrador">Indica se o perfil é o Administrador.</param>
/// <param name="Versao">Versão do acesso.</param>
public sealed record RespostaAcesso(Guid Id, Guid UtilizadorId, string Nome, string Email, Guid PerfilId, string Perfil, bool Administrador, int Versao);
