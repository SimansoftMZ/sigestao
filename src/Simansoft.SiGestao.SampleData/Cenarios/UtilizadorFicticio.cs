namespace Simansoft.SiGestao.SampleData.Cenarios;

/// <summary>Utilizador fictício, sem palavra-passe (o <see cref="Semeador"/> recebe o hash do host).</summary>
/// <param name="Nome">Nome do utilizador.</param>
/// <param name="Email">Email do utilizador.</param>
/// <param name="AdministradorInstalacao">Indica se administra a instalação.</param>
public sealed record UtilizadorFicticio(string Nome, string Email, bool AdministradorInstalacao = false);
