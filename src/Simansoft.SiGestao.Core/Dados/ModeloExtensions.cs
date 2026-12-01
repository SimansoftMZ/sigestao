using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.Core.Dados;

/// <summary>Extensões de configuração do modelo de dados.</summary>
public static class ModeloExtensions
{
    /// <summary>Nome do filtro de consulta que isola os dados por empresa.</summary>
    public const string FiltroEmpresa = "Empresa";

    /// <summary>Nome da anotação que marca um texto sem limite de tamanho.</summary>
    public const string AnotacaoTextoLivre = "SiGestao:TextoLivre";

    /// <summary>Marca a propriedade como texto livre, isenta do limite de tamanho exigido às restantes.</summary>
    /// <param name="propriedade">Propriedade a marcar.</param>
    /// <returns>A mesma propriedade, para encadear.</returns>
    /// <typeparam name="T">Tipo da propriedade; tem de ser <see cref="string"/>.</typeparam>
    /// <exception cref="InvalidOperationException">A propriedade não é de texto.</exception>
    [CLSCompliant(false)]
    public static PropertyBuilder<T> TextoLivre<T>(this PropertyBuilder<T> propriedade)
    {
        ExigirTexto<T>();
        return propriedade.HasAnnotation(AnotacaoTextoLivre, true);
    }

    /// <summary>Marca a propriedade de um tipo complexo como texto livre, isenta do limite de tamanho exigido às restantes.</summary>
    /// <param name="propriedade">Propriedade a marcar.</param>
    /// <returns>A mesma propriedade, para encadear.</returns>
    /// <typeparam name="T">Tipo da propriedade; tem de ser <see cref="string"/>.</typeparam>
    /// <exception cref="InvalidOperationException">A propriedade não é de texto.</exception>
    [CLSCompliant(false)]
    public static ComplexTypePropertyBuilder<T> TextoLivre<T>(this ComplexTypePropertyBuilder<T> propriedade)
    {
        ExigirTexto<T>();
        return propriedade.HasAnnotation(AnotacaoTextoLivre, true);
    }

    /// <summary>Configura uma entidade de empresa: filtro «Empresa», chave estrangeira sem cascata e índice em <c>EmpresaId</c>.</summary>
    /// <param name="modelBuilder">Construtor do modelo.</param>
    /// <param name="contexto">Contexto que fornece a empresa activa ao filtro.</param>
    /// <returns>O construtor da entidade, para encadear.</returns>
    /// <typeparam name="T">Tipo da entidade.</typeparam>
    [CLSCompliant(false)]
    public static EntityTypeBuilder<T> EntidadeDeEmpresa<[DynamicallyAccessedMembers(
            DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.NonPublicConstructors
            | DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.NonPublicFields
            | DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.NonPublicProperties
            | DynamicallyAccessedMemberTypes.Interfaces)] T>(
        this ModelBuilder modelBuilder, SiGestaoDbContext contexto)
        where T : EntidadeDeEmpresa
    {
        var entidade = modelBuilder.Entity<T>();
        var tabela = entidade.Metadata.GetTableName() ?? typeof(T).Name;
        entidade.HasQueryFilter(FiltroEmpresa, e => e.EmpresaId == contexto.EmpresaActualId);
        entidade.HasOne<Empresa>().WithMany().HasForeignKey(e => e.EmpresaId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName($"FK_{tabela}_Empresa");
        entidade.HasIndex(e => e.EmpresaId, $"IX_{tabela}_Empresa");
        return entidade;
    }

    private static void ExigirTexto<T>()
    {
        if (typeof(T) != typeof(string))
        {
            throw new InvalidOperationException($"TextoLivre só se aplica a propriedades de texto, não a '{typeof(T).Name}'.");
        }
    }
}
