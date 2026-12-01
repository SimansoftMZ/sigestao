using Microsoft.EntityFrameworkCore.Metadata.Builders;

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

    private static void ExigirTexto<T>()
    {
        if (typeof(T) != typeof(string))
        {
            throw new InvalidOperationException($"TextoLivre só se aplica a propriedades de texto, não a '{typeof(T).Name}'.");
        }
    }
}
