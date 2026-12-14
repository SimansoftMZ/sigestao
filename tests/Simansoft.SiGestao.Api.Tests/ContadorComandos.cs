using System.Data.Common;

using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Simansoft.SiGestao.Api.Tests;

/// <summary>Conta os comandos que o EF Core envia à base (leitor, escalar e sem resultado, síncronos e assíncronos).</summary>
public sealed class ContadorComandos : DbCommandInterceptor
{
    private int _total;

    /// <summary>Comandos contados desde o início ou desde o último <see cref="Zerar"/>.</summary>
    public int Total => Volatile.Read(ref _total);

    /// <summary>Volta a zero.</summary>
    public void Zerar() => Interlocked.Exchange(ref _total, 0);

    /// <inheritdoc />
    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Contar();
        return result;
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Contar();
        return ValueTask.FromResult(result);
    }

    /// <inheritdoc />
    public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    {
        Contar();
        return result;
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        Contar();
        return ValueTask.FromResult(result);
    }

    /// <inheritdoc />
    public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        Contar();
        return result;
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Contar();
        return ValueTask.FromResult(result);
    }

    private void Contar() => Interlocked.Increment(ref _total);
}
