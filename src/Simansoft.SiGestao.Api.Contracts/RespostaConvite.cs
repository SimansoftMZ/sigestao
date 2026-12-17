namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Convite à empresa actual.</summary>
/// <param name="Id">Identificador do convite.</param>
/// <param name="Email">Email convidado.</param>
/// <param name="PerfilId">Identificador do perfil, ou nulo se foi apagado.</param>
/// <param name="Perfil">Nome do perfil, ou nulo se foi apagado.</param>
/// <param name="Estado">Pendente, Expirado, Aceite ou Cancelado.</param>
/// <param name="ExpiraEm">Fim da validade (UTC).</param>
/// <param name="ConvidadoPorId">Identificador de quem convidou.</param>
/// <param name="ConvidadoPor">Nome de quem convidou.</param>
/// <param name="Versao">Versão do convite.</param>
public sealed record RespostaConvite(Guid Id, string Email, Guid? PerfilId, string? Perfil, string Estado, DateTime ExpiraEm, Guid ConvidadoPorId, string ConvidadoPor, int Versao);
