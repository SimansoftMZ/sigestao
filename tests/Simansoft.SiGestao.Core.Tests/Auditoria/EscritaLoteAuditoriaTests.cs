using System.Data.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Tests.Auditoria;

/// <summary>Escritas em lote em entidades auditadas (regra A8). Sem base: a ligação lança ao abrir, o que prova se a escrita chegou a ela.</summary>
public class EscritaLoteAuditoriaTests
{
    private const string RecusaAuditada = "Numa entidade auditada, em lote só se actualiza a Versao; leia as linhas e grave pelo SaveChanges.";

    public enum Auditada
    {
        OutroCampo,
        VersaoEOutroCampo,
        Eliminar,
    }

    public enum Mista
    {
        InterfaceMista,
        TipoPartilhado,
        Projeccao,
    }

    public enum Permitida
    {
        ForaDirecta,
        DerivadoDeBaseMarcada,
        InterfaceSoDeFora,
        AuditadaSoVersao,
    }

    public enum Violacao
    {
        EmpresaId,
        EfProperty,
        FiltroIgnorado,
    }

    public static IEnumerable<TheoryDataRow<string, Auditada>> Auditadas =>
        Sgbds.Com(Auditada.OutroCampo, Auditada.VersaoEOutroCampo, Auditada.Eliminar);

    public static IEnumerable<TheoryDataRow<string, Mista>> Mistas =>
        Sgbds.Com(Mista.InterfaceMista, Mista.TipoPartilhado, Mista.Projeccao);

    public static IEnumerable<TheoryDataRow<string, Permitida>> Permitidas =>
        Sgbds.Com(Permitida.ForaDirecta, Permitida.DerivadoDeBaseMarcada, Permitida.InterfaceSoDeFora, Permitida.AuditadaSoVersao);

    public static IEnumerable<TheoryDataRow<string, Violacao>> Violacoes =>
        Sgbds.Com(Violacao.EmpresaId, Violacao.EfProperty, Violacao.FiltroIgnorado);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(Auditadas))]
    public async Task EscritaEmLote_EntidadeAuditada_RecusaAntesDaBase(string sgbd, Auditada caso)
    {
        await using var contexto = Criar(sgbd);
        var linhas = contexto.Set<EntidadeSimples>();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => caso switch
        {
            Auditada.OutroCampo => linhas.ExecuteUpdateAsync(s => s.SetProperty(e => e.Nome, "B"), Ct),
            Auditada.VersaoEOutroCampo => linhas.ExecuteUpdateAsync(
                s => s.SetProperty(e => e.Versao, e => e.Versao + 1).SetProperty(e => e.Nome, "B"), Ct),
            _ => linhas.ExecuteDeleteAsync(Ct),
        });

        Assert.Equal(RecusaAuditada, ex.Message);
    }

    [Theory]
    [MemberData(nameof(Mistas))]
    public async Task EscritaEmLote_TipoComAlgumaAuditada_Recusa(string sgbd, Mista caso)
    {
        await using var contexto = Criar(sgbd);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => caso switch
        {
            // A fonte é a entidade fora; o TSource é a interface, que também cobre uma auditada.
            Mista.InterfaceMista => ((IQueryable<IComNome>)contexto.Set<EntidadeFora>()).ExecuteDeleteAsync(Ct),
            Mista.TipoPartilhado => contexto.Set<EntidadePartilhada>(EntidadePartilhada.Fora).ExecuteDeleteAsync(Ct),
            _ => contexto.Set<EntidadeFora>().Select(e => new { e.Id }).ExecuteDeleteAsync(Ct),
        });

        Assert.Equal(RecusaAuditada, ex.Message);
    }

    [Theory]
    [MemberData(nameof(Permitidas))]
    public async Task EscritaEmLote_ForaDaAuditoria_ChegaABase(string sgbd, Permitida caso)
    {
        await using var contexto = Criar(sgbd);

        await Assert.ThrowsAsync<ChegouABaseException>(() => caso switch
        {
            Permitida.ForaDirecta => contexto.Set<EntidadeFora>().ExecuteUpdateAsync(s => s.SetProperty(e => e.Descricao, "B"), Ct),
            Permitida.DerivadoDeBaseMarcada => contexto.Set<DerivadoDeFora>().ExecuteDeleteAsync(Ct),
            Permitida.InterfaceSoDeFora => ((IQueryable<ISoFora>)contexto.Set<EntidadeFora>()).ExecuteDeleteAsync(Ct),
            _ => contexto.Set<EntidadeSimples>().ExecuteUpdateAsync(s => s.SetProperty(e => e.Versao, e => e.Versao + 1), Ct),
        });
    }

    [Theory]
    [MemberData(nameof(Violacoes))]
    public async Task EscritaEmLote_AuditadaComOutraViolacao_MantemMensagem(string sgbd, Violacao caso)
    {
        await using var contexto = Criar(sgbd);
        var linhas = contexto.Set<EntidadeSimples>();
        var destino = Guid.CreateVersion7();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => caso switch
        {
            Violacao.EmpresaId => linhas.ExecuteUpdateAsync(s => s.SetProperty(e => e.EmpresaId, destino), Ct),
            Violacao.EfProperty => linhas.ExecuteUpdateAsync(s => s.SetProperty(e => EF.Property<string>(e, "Nome"), "B"), Ct),
            _ => linhas.IgnoreQueryFilters().ExecuteDeleteAsync(Ct),
        });

        var esperada = caso switch
        {
            Violacao.EmpresaId => "Não é permitido atribuir a empresa numa actualização em lote.",
            Violacao.EfProperty => "Forma não reconhecida de actualização em lote; recusada.",
            _ => "Uma escrita em lote não pode ignorar o filtro da empresa.",
        };
        Assert.Equal(esperada, ex.Message);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ExecuteUpdate_SeletorPorNavegacao_Recusa(string sgbd)
    {
        await using var contexto = Criar(sgbd);

        // A entidade escrita está fora da auditoria, mas a coluna é da tabela de uma auditada.
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            contexto.Set<EntidadeFora>().ExecuteUpdateAsync(s => s.SetProperty(e => e.Simples!.Nome, "B"), Ct));

        Assert.Equal("Forma não reconhecida de actualização em lote; recusada.", ex.Message);
    }

    private static ContextoProva Criar(string sgbd) => ContextoProva.Criar(sgbd, new SemBase());

    private sealed class ChegouABaseException : Exception;

    private sealed class SemBase : DbConnectionInterceptor
    {
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
            throw new ChegouABaseException();
    }
}
