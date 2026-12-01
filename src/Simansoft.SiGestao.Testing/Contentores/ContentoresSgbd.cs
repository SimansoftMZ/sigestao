using System.Collections.Concurrent;

namespace Simansoft.SiGestao.Testing.Contentores;

/// <summary>Contentores dos SGBD suportados; cada um arranca no primeiro pedido e pára com o conjunto.</summary>
public sealed class ContentoresSgbd : IAsyncDisposable
{
    /// <summary>PostgreSQL.</summary>
    public const string PostgreSql = "PostgreSql";

    /// <summary>SQL Server.</summary>
    public const string SqlServer = "SqlServer";

    private readonly ConcurrentDictionary<string, Lazy<Task<ContentorSgbd>>> _contentores = new();

    /// <summary>Devolve o contentor do SGBD, arrancando-o se for o primeiro pedido.</summary>
    /// <param name="sgbd"><see cref="PostgreSql"/> ou <see cref="SqlServer"/>.</param>
    /// <param name="cancelamento">Cancelamento da espera (não do arranque, que é partilhado).</param>
    /// <returns>O contentor pronto a usar.</returns>
    public Task<ContentorSgbd> ObterAsync(string sgbd, CancellationToken cancelamento = default) =>
        _contentores.GetOrAdd(sgbd, Iniciar).Value.WaitAsync(cancelamento);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        foreach (var contentor in _contentores.Values)
        {
            if (contentor.Value.IsCompletedSuccessfully)
            {
                await contentor.Value.Result.DisposeAsync();
            }
        }
    }

    private static Lazy<Task<ContentorSgbd>> Iniciar(string sgbd) => new(async () =>
    {
        ContentorSgbd contentor = sgbd switch
        {
            PostgreSql => new ContentorPostgreSql(),
            SqlServer => new ContentorSqlServer(),
            _ => throw new ArgumentOutOfRangeException(nameof(sgbd), sgbd, "SGBD desconhecido."),
        };
        await contentor.IniciarAsync(CancellationToken.None);
        return contentor;
    });
}
