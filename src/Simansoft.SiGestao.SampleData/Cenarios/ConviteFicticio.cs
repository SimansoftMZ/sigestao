namespace Simansoft.SiGestao.SampleData.Cenarios;

/// <summary>Convite fictício a uma empresa, feito pelo primeiro Administrador da empresa.</summary>
/// <param name="Email">Email convidado; não pode ser de um utilizador do cenário.</param>
/// <param name="Perfil"><c>Administrador</c> ou o nome de um perfil da empresa.</param>
public sealed record ConviteFicticio(string Email, string Perfil);
