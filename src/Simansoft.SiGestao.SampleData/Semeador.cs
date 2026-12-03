using System.Data;

using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.SampleData.Cenarios;

namespace Simansoft.SiGestao.SampleData;

/// <summary>Grava um <see cref="Cenario"/> numa base sem empresas.</summary>
public static class Semeador
{
    /// <summary>Semeia o cenário; recusa se a base já tem empresas.</summary>
    [CLSCompliant(false)]
    public static async Task SemearAsync(SiGestaoDbContext contexto, Cenario cenario, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(cenario);

        await using var transaccao = await contexto.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancelamento);
        if (await contexto.Set<Empresa>().AnyAsync(cancelamento))
        {
            throw new InvalidOperationException("A base já tem empresas; o semear só corre numa base sem empresas.");
        }

        contexto.Set<Empresa>().AddRange(cenario.CriarEmpresas());
        await contexto.SaveChangesAsync(cancelamento);
        await transaccao.CommitAsync(cancelamento);
    }
}
