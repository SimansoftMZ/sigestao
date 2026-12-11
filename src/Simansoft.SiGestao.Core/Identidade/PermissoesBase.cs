using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Simansoft.SiGestao.Core.Identidade;

/// <summary>Permissões da base, sempre presentes no <see cref="CatalogoPermissoes"/>, e o registo das dos módulos.</summary>
public static class PermissoesBase
{
    /// <summary>Alterar o nome e o fuso da empresa.</summary>
    public static Permissao EmpresaAlterar { get; } = new("Empresa.Alterar", "Alterar o nome e o fuso da empresa");

    /// <summary>Criar, alterar e apagar perfis.</summary>
    public static Permissao PerfisGerir { get; } = new("Perfis.Gerir", "Criar, alterar e apagar perfis");

    /// <summary>Dar, alterar e retirar acessos.</summary>
    public static Permissao AcessosGerir { get; } = new("Acessos.Gerir", "Dar, alterar e retirar acessos");

    /// <summary>Redefinir a palavra-passe de um utilizador.</summary>
    public static Permissao UtilizadoresRedefinirPalavraPasse { get; } = new("Utilizadores.RedefinirPalavraPasse", "Redefinir a palavra-passe de um utilizador");

    internal static IReadOnlyList<Permissao> Todas { get; } =
        [EmpresaAlterar, PerfisGerir, AcessosGerir, UtilizadoresRedefinirPalavraPasse];

    /// <summary>Regista as permissões de um módulo e o <see cref="CatalogoPermissoes"/>, que junta sempre a base antes das dos módulos e substitui um catálogo já registado.</summary>
    /// <param name="servicos">Colecção de serviços.</param>
    /// <param name="permissoes">Permissões do módulo.</param>
    /// <returns>A mesma colecção de serviços.</returns>
    /// <exception cref="ArgumentException">Algum código já está registado, na base ou noutro módulo (sem distinguir maiúsculas).</exception>
    public static IServiceCollection AddPermissoes(this IServiceCollection servicos, params Permissao[] permissoes)
    {
        ArgumentNullException.ThrowIfNull(servicos);
        ArgumentNullException.ThrowIfNull(permissoes);

        var registadas = servicos
            .Where(d => d.ServiceType == typeof(Permissao) && !d.IsKeyedService)
            .Select(d => d.ImplementationInstance)
            .OfType<Permissao>();
        _ = new CatalogoPermissoes([.. Todas, .. registadas, .. permissoes]);

        foreach (var permissao in permissoes)
        {
            servicos.AddSingleton(permissao);
        }

        servicos.RemoveAll<CatalogoPermissoes>();
        servicos.AddSingleton(static sp => new CatalogoPermissoes([.. Todas, .. sp.GetServices<Permissao>()]));
        return servicos;
    }
}
