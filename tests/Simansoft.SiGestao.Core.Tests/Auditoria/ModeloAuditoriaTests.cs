using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Tests.Dados;

namespace Simansoft.SiGestao.Core.Tests.Auditoria;

/// <summary>O modelo de execução da auditoria, que é o que a captura lê. Corre sem SGBD.</summary>
public class ModeloAuditoriaTests
{
    private static ContextoTeste Criar() => new(
        new DbContextOptionsBuilder<ContextoTeste>()
            .UseNpgsql("Host=localhost;Database=sem_ligacao;Username=x;Password=x")
            .Options,
        new EmpresaActual(),
        new ContextoAuditoria(TimeProvider.System));

    [Fact]
    public void Model_RegistoAuditoria_ColunasIndicesEFiltro()
    {
        using var contexto = Criar();

        var tipo = contexto.Model.FindEntityType(typeof(RegistoAuditoria))!;

        Assert.Equal("RegistoAuditoria", tipo.GetTableName());
        // Nome, tamanho e se aceita nulo.
        string[] colunas =
        [
            "Accao|100|False", "AfectadoId||True", "AutorId||True", "Correlacao||False", "Dados||False",
            "EmpresaId||True", "Entidade|100|True", "EntidadeId||True", "Id||False", "Ip|45|True",
            "Momento||False", "Origem|20|False", "Versao||False",
        ];
        Assert.Equal(
            colunas,
            tipo.GetProperties().Select(p => $"{p.Name}|{p.GetMaxLength()}|{p.IsNullable}").Order(StringComparer.Ordinal));
        Assert.Equal(true, tipo.FindProperty("Dados")!.FindAnnotation(ModeloExtensions.AnotacaoTextoLivre)?.Value);
        Assert.Equal(ModeloExtensions.FiltroEmpresa, Assert.Single(tipo.GetDeclaredQueryFilters()).Key);
        string[] indices =
        [
            "IX_RegAud_Afectado_Momento:AfectadoId,Momento",
            "IX_RegAud_Empresa_Momento:EmpresaId,Momento",
            "IX_RegAud_Entidade:EntidadeId",
        ];
        Assert.Equal(
            indices,
            tipo.GetIndexes()
                .Select(i => $"{i.GetDatabaseName()}:{string.Join(',', i.Properties.Select(p => p.Name))}")
                .Order(StringComparer.Ordinal));
        Assert.Empty(tipo.GetForeignKeys());
    }

    [Fact]
    public void Model_MarcasDaBase_SaoSoAsDaEspecificacao()
    {
        using var contexto = Criar();

        var tipos = contexto.Model.GetEntityTypes().Where(t => t.ClrType.Assembly == typeof(Entidade).Assembly).ToList();

        string[] fora =
        [
            "ChaveAcesso.Contador", "ChaveAcesso.UltimaUtilizacaoEm", "ContadorSerie", "LoginExterno.UltimaUtilizacaoEm",
            "RegistoAuditoria", "Utilizador.BloqueadoAte", "Utilizador.TentativasFalhadas",
        ];
        Assert.Equal(fora, Marcados(tipos, "SiGestao:ForaDaAuditoria"));
        string[] ocultos = ["Utilizador.CarimboSeguranca", "Utilizador.HashPalavraPasse"];
        Assert.Equal(ocultos, Marcados(tipos, "SiGestao:OcultoNaAuditoria"));
        string[] afectam = ["Acesso.UtilizadorId", "ChaveAcesso.UtilizadorId", "LoginExterno.UtilizadorId"];
        Assert.Equal(afectam, Marcados(tipos, "SiGestao:AfectaUtilizador"));
    }

    private static IEnumerable<string> Marcados(List<IEntityType> tipos, string anotacao) =>
        tipos.Where(t => t.FindAnnotation(anotacao) is not null).Select(t => t.ClrType.Name)
            .Concat(tipos.SelectMany(t => t.GetProperties()
                .Where(p => p.FindAnnotation(anotacao) is not null)
                .Select(p => $"{t.ClrType.Name}.{p.Name}")))
            .Order(StringComparer.Ordinal);
}
