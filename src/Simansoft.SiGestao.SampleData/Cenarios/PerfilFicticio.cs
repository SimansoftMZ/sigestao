namespace Simansoft.SiGestao.SampleData.Cenarios;

/// <summary>Perfil fictício de uma empresa.</summary>
/// <param name="Nome">Nome do perfil.</param>
/// <param name="Permissoes">Códigos das permissões do catálogo.</param>
public sealed record PerfilFicticio(string Nome, IReadOnlyList<string> Permissoes);
