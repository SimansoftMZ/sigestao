namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Dados do utilizador autenticado e das suas empresas: <c>GET /v1/seguranca/eu</c>.</summary>
/// <param name="Id">Identificador do utilizador.</param>
/// <param name="Nome">Nome do utilizador.</param>
/// <param name="Email">Email do utilizador.</param>
/// <param name="AdministradorInstalacao">Indica se administra a instalação.</param>
/// <param name="MudarPalavraPasse">Indica se tem de mudar a palavra-passe.</param>
/// <param name="Empresas">Empresas a que tem acesso, por ordem do nome.</param>
public sealed record RespostaEu(
    Guid Id,
    string Nome,
    string Email,
    bool AdministradorInstalacao,
    bool MudarPalavraPasse,
    IReadOnlyList<RespostaEuEmpresa> Empresas);
