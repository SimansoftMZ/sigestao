namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Empresa a que o utilizador tem acesso, na resposta de <c>GET /v1/seguranca/eu</c>.</summary>
/// <param name="Id">Identificador da empresa.</param>
/// <param name="Nome">Nome da empresa.</param>
/// <param name="Perfil">Nome do perfil do utilizador na empresa.</param>
/// <param name="Administrador">Indica se o perfil é o Administrador.</param>
public sealed record RespostaEuEmpresa(Guid Id, string Nome, string Perfil, bool Administrador);
