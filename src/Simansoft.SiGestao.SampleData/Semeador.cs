using System.Data;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Numeracao;
using Simansoft.SiGestao.SampleData.Cenarios;

namespace Simansoft.SiGestao.SampleData;

/// <summary>Grava um <see cref="Cenario"/> numa base sem empresas.</summary>
public static class Semeador
{
    /// <summary>
    /// Semeia o cenário; recusa se a base já tem empresas. As empresas gravam-se com um contexto sem empresa activa
    /// e as séries de cada empresa com um contexto próprio, na mesma ligação e na mesma transacção.
    /// </summary>
    /// <param name="criarContexto">Cria um contexto novo para a <see cref="EmpresaActual"/> recebida.</param>
    /// <param name="cenario">Cenário a gravar.</param>
    /// <param name="cancelamento">Cancelamento.</param>
    [CLSCompliant(false)]
    public static async Task SemearAsync(Func<EmpresaActual, SiGestaoDbContext> criarContexto, Cenario cenario, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(criarContexto);
        ArgumentNullException.ThrowIfNull(cenario);

        await using var raiz = criarContexto(new EmpresaActual());
        await using var transaccao = await raiz.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancelamento);
        if (await raiz.Set<Empresa>().AnyAsync(cancelamento))
        {
            throw new InvalidOperationException("A base já tem empresas; o semear só corre numa base sem empresas.");
        }

        var empresas = cenario.CriarEmpresas();
        raiz.Set<Empresa>().AddRange(empresas);
        await raiz.SaveChangesAsync(cancelamento);

        foreach (var empresa in empresas)
        {
            var series = cenario.CriarSeries(empresa);
            if (series.Count == 0)
            {
                continue;
            }

            var actual = new EmpresaActual();
            actual.Definir(empresa.Id);
            await using var contexto = criarContexto(actual);
            contexto.Database.SetDbConnection(raiz.Database.GetDbConnection());
            await contexto.Database.UseTransactionAsync(transaccao.GetDbTransaction(), cancelamento);
            contexto.Set<Serie>().AddRange(series.Select(s => new Serie(s.TipoDocumento, s.Codigo, s.UltimoNumero, s.UltimaData)));
            await contexto.SaveChangesAsync(cancelamento);
        }

        await transaccao.CommitAsync(cancelamento);
    }
}
