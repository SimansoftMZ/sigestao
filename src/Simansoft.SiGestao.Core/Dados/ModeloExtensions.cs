using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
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

    internal const string AnotacaoForaDaAuditoria = "SiGestao:ForaDaAuditoria";

    internal const string AnotacaoOcultoNaAuditoria = "SiGestao:OcultoNaAuditoria";

    internal const string AnotacaoAfectaUtilizador = "SiGestao:AfectaUtilizador";

    private const string NomeEmpresaId = nameof(global::Simansoft.SiGestao.Core.Dados.EntidadeDeEmpresa.EmpresaId);

    private const DynamicallyAccessedMemberTypes MembrosDoModelo =
        DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.NonPublicConstructors
        | DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.NonPublicFields
        | DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.NonPublicProperties
        | DynamicallyAccessedMemberTypes.Interfaces;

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

    /// <summary>Deixa a entidade fora da auditoria.</summary>
    /// <param name="entidade">Entidade a marcar.</param>
    /// <returns>O mesmo construtor, para encadear.</returns>
    /// <typeparam name="T">Tipo da entidade.</typeparam>
    [CLSCompliant(false)]
    public static EntityTypeBuilder<T> ForaDaAuditoria<[DynamicallyAccessedMembers(MembrosDoModelo)] T>(this EntityTypeBuilder<T> entidade)
        where T : class =>
        entidade.HasAnnotation(AnotacaoForaDaAuditoria, true);

    /// <summary>Deixa a propriedade fora da auditoria.</summary>
    /// <param name="propriedade">Propriedade a marcar.</param>
    /// <returns>A mesma propriedade, para encadear.</returns>
    /// <typeparam name="T">Tipo da propriedade.</typeparam>
    [CLSCompliant(false)]
    public static PropertyBuilder<T> ForaDaAuditoria<T>(this PropertyBuilder<T> propriedade) =>
        propriedade.HasAnnotation(AnotacaoForaDaAuditoria, true);

    /// <summary>Deixa a propriedade de um tipo complexo fora da auditoria.</summary>
    /// <param name="propriedade">Propriedade a marcar.</param>
    /// <returns>A mesma propriedade, para encadear.</returns>
    /// <typeparam name="T">Tipo da propriedade.</typeparam>
    [CLSCompliant(false)]
    public static ComplexTypePropertyBuilder<T> ForaDaAuditoria<T>(this ComplexTypePropertyBuilder<T> propriedade) =>
        propriedade.HasAnnotation(AnotacaoForaDaAuditoria, true);

    /// <summary>Marca a propriedade como segredo: a auditoria regista que mudou, sem o valor.</summary>
    /// <param name="propriedade">Propriedade a marcar.</param>
    /// <returns>A mesma propriedade, para encadear.</returns>
    /// <typeparam name="T">Tipo da propriedade.</typeparam>
    [CLSCompliant(false)]
    public static PropertyBuilder<T> OcultoNaAuditoria<T>(this PropertyBuilder<T> propriedade) =>
        propriedade.HasAnnotation(AnotacaoOcultoNaAuditoria, true);

    /// <summary>Marca a propriedade de um tipo complexo como segredo: a auditoria regista que mudou, sem o valor.</summary>
    /// <param name="propriedade">Propriedade a marcar.</param>
    /// <returns>A mesma propriedade, para encadear.</returns>
    /// <typeparam name="T">Tipo da propriedade.</typeparam>
    [CLSCompliant(false)]
    public static ComplexTypePropertyBuilder<T> OcultoNaAuditoria<T>(this ComplexTypePropertyBuilder<T> propriedade) =>
        propriedade.HasAnnotation(AnotacaoOcultoNaAuditoria, true);

    /// <summary>Marca a propriedade como o identificador do utilizador afectado pelas alterações à entidade.</summary>
    /// <param name="propriedade">Propriedade a marcar.</param>
    /// <returns>A mesma propriedade, para encadear.</returns>
    /// <typeparam name="T">Tipo da propriedade; tem de ser <see cref="Guid"/> ou <see cref="Guid"/> anulável.</typeparam>
    /// <exception cref="InvalidOperationException">A propriedade não é um <see cref="Guid"/>.</exception>
    [CLSCompliant(false)]
    public static PropertyBuilder<T> AfectaUtilizador<T>(this PropertyBuilder<T> propriedade)
    {
        if (typeof(T) != typeof(Guid) && typeof(T) != typeof(Guid?))
        {
            throw new InvalidOperationException($"AfectaUtilizador só se aplica a propriedades Guid, não a '{typeof(T).Name}'.");
        }

        return propriedade.HasAnnotation(AnotacaoAfectaUtilizador, true);
    }

    /// <summary>Configura uma entidade de empresa: filtro «Empresa», chave estrangeira sem cascata e chave alternativa <c>(EmpresaId, Id)</c>.</summary>
    /// <param name="modelBuilder">Construtor do modelo.</param>
    /// <param name="contexto">Contexto que fornece a empresa activa ao filtro.</param>
    /// <returns>O construtor da entidade, para encadear.</returns>
    /// <typeparam name="T">Tipo da entidade.</typeparam>
    [CLSCompliant(false)]
    public static EntityTypeBuilder<T> EntidadeDeEmpresa<[DynamicallyAccessedMembers(MembrosDoModelo)] T>(
        this ModelBuilder modelBuilder, SiGestaoDbContext contexto)
        where T : EntidadeDeEmpresa
    {
        var entidade = modelBuilder.Entity<T>();
        var tabela = entidade.Metadata.GetTableName() ?? typeof(T).Name;
        entidade.HasQueryFilter(FiltroEmpresa, e => e.EmpresaId == contexto.EmpresaActualId);
        entidade.HasOne<Empresa>().WithMany().HasForeignKey(e => e.EmpresaId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName($"FK_{tabela}_Empresa");
        entidade.HasAlternateKey(NomeEmpresaId, nameof(Entidade.Id)).HasName($"AK_{tabela}_Empresa");
        entidade.Property(e => e.EmpresaId).HasValueGenerator((_, _) => EmpresaActivaValueGenerator.Instancia);
        entidade.Property(e => e.Id).ValueGeneratedNever();
        return entidade;
    }

    /// <summary>
    /// Liga a entidade a outra de empresa por uma chave estrangeira composta <c>(EmpresaId, referência)</c>,
    /// que a base recusa entre empresas (ADR 0025).
    /// </summary>
    /// <param name="entidade">Construtor da entidade dependente.</param>
    /// <param name="referencia">Propriedade com o <c>Id</c> da entidade referida.</param>
    /// <param name="eliminacao">Comportamento ao apagar a referida: <c>Restrict</c>, <c>Cascade</c> ou <c>ClientSetNull</c>. O SQL Server recusa dois caminhos de cascata para a mesma tabela (erro 1785): duas referências <c>Cascade</c> da mesma entidade para a mesma referida, ou <c>A→B→C</c> e <c>A→C</c>; nesses casos só um caminho pode ser <c>Cascade</c> e os outros usam <c>Restrict</c> ou <c>ClientSetNull</c>.</param>
    /// <param name="navegacao">Navegação para a referida, se existir.</param>
    /// <param name="navegacaoInversa">Colecção da referida com as entidades dependentes, se existir.</param>
    /// <returns>O construtor da entidade, para encadear.</returns>
    /// <typeparam name="T">Tipo da entidade dependente.</typeparam>
    /// <typeparam name="TReferida">Tipo da entidade referida.</typeparam>
    /// <exception cref="ArgumentException">Eliminação não permitida, ou expressão que não é propriedade directa de <typeparamref name="T"/>.</exception>
    [CLSCompliant(false)]
    public static EntityTypeBuilder<T> ReferenciaDeEmpresa<
        [DynamicallyAccessedMembers(MembrosDoModelo)] T,
        [DynamicallyAccessedMembers(MembrosDoModelo)] TReferida>(
        this EntityTypeBuilder<T> entidade,
        Expression<Func<T, Guid?>> referencia,
        DeleteBehavior eliminacao,
        Expression<Func<T, TReferida?>>? navegacao = null,
        Expression<Func<TReferida, IEnumerable<T>?>>? navegacaoInversa = null)
        where T : EntidadeDeEmpresa
        where TReferida : EntidadeDeEmpresa
    {
        ArgumentNullException.ThrowIfNull(entidade);
        ArgumentNullException.ThrowIfNull(referencia);
        if (eliminacao is not (DeleteBehavior.Restrict or DeleteBehavior.Cascade or DeleteBehavior.ClientSetNull))
        {
            throw new ArgumentException(
                $"A eliminação '{eliminacao}' não é permitida numa referência de empresa; use Restrict, Cascade ou ClientSetNull.",
                nameof(eliminacao));
        }

        var corpo = referencia.Body is UnaryExpression { NodeType: ExpressionType.Convert } conversao ? conversao.Operand : referencia.Body;
        if (corpo is not MemberExpression { Member: PropertyInfo propriedade, Expression: ParameterExpression })
        {
            throw new ArgumentException("A referência tem de ser uma propriedade directa da entidade.", nameof(referencia));
        }

        var nome = propriedade.Name;
        var tabela = entidade.Metadata.GetTableName() ?? typeof(T).Name;
        var curto = nome.EndsWith("Id", StringComparison.Ordinal) && nome.Length > 2 ? nome[..^2] : nome;
        var chaveEstrangeira = entidade.HasOne(navegacao).WithMany(navegacaoInversa)
            .HasForeignKey(NomeEmpresaId, nome)
            .HasPrincipalKey(NomeEmpresaId, nameof(Entidade.Id))
            .OnDelete(eliminacao)
            .HasConstraintName($"FK_{tabela}_{curto}");

        var indice = entidade.Metadata.FindIndex(chaveEstrangeira.Metadata.Properties);
        indice?.SetDatabaseName($"IX_{tabela}_{curto}");
        return entidade;
    }

    internal static bool EstaForaDaAuditoria(this IReadOnlyEntityType entidade) =>
        entidade.GetAllBaseTypesInclusive().Any(t => t.FindAnnotation(AnotacaoForaDaAuditoria) is not null);

    private static void ExigirTexto<T>()
    {
        if (typeof(T) != typeof(string))
        {
            throw new InvalidOperationException($"TextoLivre só se aplica a propriedades de texto, não a '{typeof(T).Name}'.");
        }
    }
}
