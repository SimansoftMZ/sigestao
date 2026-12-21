using System.Data.Common;

using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Simansoft.SiGestao.Api.Tests;

/// <summary>Corre uma acção uma só vez, antes da N-ésima consulta (<c>SELECT</c>) que menciona uma tabela. A acção pode gravar um rival por outra ligação.</summary>
public sealed class AntesDeConsultar : DbCommandInterceptor
{
    private Func<Task>? _accao;
    private volatile string? _tabela;
    private int _faltam;

    /// <summary>Arma a acção para a <paramref name="ordem"/>-ésima consulta à <paramref name="tabela"/>, contada a partir de agora.</summary>
    public void Armar(string tabela, int ordem, Func<Task> accao)
    {
        _accao = accao;
        _faltam = ordem;
        _tabela = tabela;
    }

    /// <inheritdoc />
    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        var tabela = _tabela;
        if (tabela is not null
            && command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
            && command.CommandText.Contains(tabela, StringComparison.Ordinal)
            && Interlocked.Decrement(ref _faltam) == 0)
        {
            // Desarma antes de correr: a acção grava por outro contexto, que passa por este interceptor.
            _tabela = null;
            await _accao!();
        }

        return result;
    }
}
