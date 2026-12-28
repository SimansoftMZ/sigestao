using System.Data.Common;

using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Simansoft.SiGestao.Api.Tests;

/// <summary>Faz o próximo commit falhar, uma só vez, com a excepção armada, antes de a base confirmar: a transacção desfaz-se no <c>Dispose</c>.</summary>
public sealed class FalhaNoCommit : DbTransactionInterceptor
{
    private Exception? _excepcao;

    /// <summary>Verdadeiro enquanto a excepção armada não rebentar num commit.</summary>
    public bool Armada => _excepcao is not null;

    /// <summary>Arma a excepção para o próximo commit.</summary>
    public void Armar(Exception excepcao) => Interlocked.Exchange(ref _excepcao, excepcao);

    /// <inheritdoc />
    public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        var excepcao = Interlocked.Exchange(ref _excepcao, null);
        return excepcao is null ? ValueTask.FromResult(result) : throw excepcao;
    }
}
