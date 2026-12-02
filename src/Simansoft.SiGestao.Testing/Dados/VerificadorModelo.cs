using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Testing.Dados;

/// <summary>Verifica as regras de portabilidade entre SGBD do modelo (ADR 0004).</summary>
public static class VerificadorModelo
{
    private const int MaximoIdentificador = 30;

    /// <summary>Lista as violações das regras do modelo.</summary>
    /// <param name="modelo">Modelo de desenho (<c>IDesignTimeModel.Model</c>).</param>
    /// <returns>Uma mensagem por violação; vazia se o modelo é conforme.</returns>
    [CLSCompliant(false)]
    public static IReadOnlyList<string> Verificar(IModel modelo)
    {
        var violacoes = new List<string>();
        foreach (var entidade in modelo.GetEntityTypes())
        {
            VerificarEntidade(entidade, violacoes);
        }

        return violacoes;
    }

    private static void VerificarEntidade(IEntityType entidade, List<string> violacoes)
    {
        var nome = entidade.DisplayName();
        // Os nomes por omissão de chaves e índices derivam da tabela: uma tabela longa é uma só violação.
        var tabelaLonga = entidade.GetTableName()?.Length > MaximoIdentificador;
        Identificador("Tabela", entidade.GetTableName());
        foreach (var chaveEstrangeira in entidade.GetDeclaredForeignKeys())
        {
            VerificarChaveEstrangeira(chaveEstrangeira, nome, violacoes);
        }

        if (!tabelaLonga)
        {
            foreach (var chave in entidade.GetDeclaredKeys())
            {
                Identificador("Chave", chave.GetName());
            }

            foreach (var indice in entidade.GetDeclaredIndexes())
            {
                Identificador("Índice", indice.GetDatabaseName());
            }

            foreach (var chaveEstrangeira in entidade.GetDeclaredForeignKeys())
            {
                Identificador("Chave estrangeira", chaveEstrangeira.GetConstraintName());
            }
        }

        if (entidade.BaseType is null
            && entidade.ClrType.IsAssignableTo(typeof(EntidadeDeEmpresa))
            && !entidade.GetDeclaredQueryFilters().Any(f => f.Key == ModeloExtensions.FiltroEmpresa))
        {
            violacoes.Add($"A entidade {nome} é de empresa e não tem o filtro «{ModeloExtensions.FiltroEmpresa}».");
        }

        VerificarPropriedades(entidade, nome);

        void VerificarPropriedades(ITypeBase tipo, string prefixo)
        {
            foreach (var propriedade in tipo.GetDeclaredProperties())
            {
                VerificarPropriedade(prefixo, propriedade, violacoes);
                Identificador("Coluna", propriedade.GetColumnName());
            }

            foreach (var complexa in tipo.GetDeclaredComplexProperties())
            {
                VerificarPropriedades(complexa.ComplexType, $"{prefixo}.{complexa.Name}");
            }
        }

        void Identificador(string tipo, string? identificador)
        {
            if (identificador?.Length > MaximoIdentificador)
            {
                violacoes.Add($"{tipo} '{identificador}' de {nome} excede {MaximoIdentificador} caracteres.");
            }
        }
    }

    private static void VerificarChaveEstrangeira(IForeignKey chave, string entidade, List<string> violacoes)
    {
        var nome = chave.GetConstraintName() ?? string.Join(", ", chave.Properties.Select(p => p.Name));
        var posicao = chave.Properties.ToList().FindIndex(p => p.Name == nameof(EntidadeDeEmpresa.EmpresaId));
        if (chave.DeleteBehavior == DeleteBehavior.SetNull && posicao >= 0)
        {
            violacoes.Add($"A chave estrangeira '{nome}' de {entidade} usa SetNull com EmpresaId, que falha na base; use ClientSetNull.");
        }

        if (chave.DeclaringEntityType.ClrType.IsAssignableTo(typeof(EntidadeDeEmpresa))
            && chave.PrincipalEntityType.ClrType.IsAssignableTo(typeof(EntidadeDeEmpresa))
            && (posicao < 0
                || chave.PrincipalKey.Properties.ToList().FindIndex(p => p.Name == nameof(EntidadeDeEmpresa.EmpresaId)) != posicao))
        {
            violacoes.Add($"A chave estrangeira '{nome}' de {entidade} liga entidades de empresa sem EmpresaId, na mesma posição, na chave e na referida.");
        }
    }

    private static void VerificarPropriedade(string entidade, IProperty propriedade, List<string> violacoes)
    {
        var nome = $"{entidade}.{propriedade.Name}";
        var tipo = propriedade.GetValueConverter()?.ProviderClrType ?? propriedade.GetProviderClrType() ?? propriedade.ClrType;
        tipo = Nullable.GetUnderlyingType(tipo) ?? tipo;
        var indexada = propriedade.IsKey() || propriedade.IsIndex() || propriedade.IsForeignKey();

        if (tipo == typeof(decimal) && propriedade.GetPrecision() is null)
        {
            violacoes.Add($"A propriedade {nome} é decimal sem HasPrecision.");
        }

        if (tipo == typeof(string) && propriedade.GetMaxLength() is null
            && (indexada || propriedade.FindAnnotation(ModeloExtensions.AnotacaoTextoLivre) is null))
        {
            violacoes.Add(indexada
                ? $"A propriedade {nome} é texto em chave, índice ou chave estrangeira sem HasMaxLength."
                : $"A propriedade {nome} é texto sem HasMaxLength nem TextoLivre().");
        }

        foreach (var anotacao in new[]
        {
            RelationalAnnotationNames.ColumnType,
            RelationalAnnotationNames.DefaultValueSql,
            RelationalAnnotationNames.ComputedColumnSql,
        })
        {
            if (propriedade.FindAnnotation(anotacao) is not null)
            {
                violacoes.Add($"A propriedade {nome} usa a construção de SGBD '{anotacao}'.");
            }
        }

        if (propriedade.IsConcurrencyToken && propriedade.ValueGenerated == ValueGenerated.OnAddOrUpdate)
        {
            violacoes.Add($"A propriedade {nome} usa IsRowVersion, específico de SGBD.");
        }
    }
}
