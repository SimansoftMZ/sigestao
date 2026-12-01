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
    [CLSCompliant(false)]
    public static PropertyBuilder<string> TextoLivre(this PropertyBuilder<string> propriedade) =>
        propriedade.HasAnnotation(AnotacaoTextoLivre, true);
}
