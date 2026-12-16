namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Utilizador, nas respostas de <c>/v1/seguranca/utilizadores</c>; nunca traz segredos.</summary>
/// <param name="Id">Identificador do utilizador.</param>
/// <param name="Nome">Nome do utilizador.</param>
/// <param name="Email">Email do utilizador.</param>
/// <param name="Activo">Indica se o utilizador pode entrar.</param>
/// <param name="AdministradorInstalacao">Indica se administra a instalação.</param>
/// <param name="MudarPalavraPasse">Indica se tem de mudar a palavra-passe na próxima entrada.</param>
/// <param name="Versao">Versão do utilizador.</param>
public sealed record RespostaUtilizador(Guid Id, string Nome, string Email, bool Activo, bool AdministradorInstalacao, bool MudarPalavraPasse, int Versao);
