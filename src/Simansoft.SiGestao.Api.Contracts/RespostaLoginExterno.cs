namespace Simansoft.SiGestao.Api.Contracts;

/// <summary>Login externo activo do utilizador, sem a chave do fornecedor.</summary>
/// <param name="Id">Identificador.</param>
/// <param name="Fornecedor">Fornecedor (Microsoft, Google, Apple ou Facebook).</param>
/// <param name="Email">Email dado pelo fornecedor, se houve.</param>
/// <param name="CriadoEm">Instante UTC da associação.</param>
/// <param name="UltimaUtilizacaoEm">Instante UTC da última utilização, se houve.</param>
public sealed record RespostaLoginExterno(Guid Id, string Fornecedor, string? Email, DateTime CriadoEm, DateTime? UltimaUtilizacaoEm);
