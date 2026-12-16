namespace Simansoft.SiGestao.SampleData.Cenarios;

/// <summary>Acesso fictício de um utilizador a uma empresa.</summary>
/// <param name="Email">Email de um utilizador do cenário.</param>
/// <param name="Perfil"><c>Administrador</c> ou o nome de um perfil da empresa.</param>
public sealed record AcessoFicticio(string Email, string Perfil);
