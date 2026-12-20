namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Chave de acesso (passkey) do utilizador, sem a chave pública.</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Nome">Nome dado à chave.</param>
/// <param name="CriadaEm">Instante UTC do registo.</param>
/// <param name="UltimaUtilizacaoEm">Instante UTC da última utilização, se houve.</param>
public sealed record RespostaChaveAcesso(Guid Id, string Nome, DateTime CriadaEm, DateTime? UltimaUtilizacaoEm);
