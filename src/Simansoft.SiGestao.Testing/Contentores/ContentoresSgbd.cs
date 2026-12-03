using System.Collections.Concurrent;

namespace Simansoft.SiGestao.Testing.Contentores;

/// <summary>Contentores dos SGBD suportados; cada um arranca no primeiro pedido e pára com o conjunto.</summary>
public sealed class ContentoresSgbd : IAsyncDisposable
{
    /// <summary>PostgreSQL.</summary>
    public const string PostgreSql = "PostgreSql";

    /// <summary>SQL Server.</summary>
    public const string SqlServer = "SqlServer";

    /// <summary>Variável de ambiente com a cadeia de ligação de uma instância externa de SQL Server (em branco: contentor).</summary>
    public const string VariavelSqlServer = "SIGESTAO_TESTES_SQLSERVER";

    private readonly ConcurrentDictionary<string, Lazy<(ContentorSgbd Contentor, Task Arranque)>> _contentores = new();
    private readonly string? _sqlServerExterno;

    /// <summary>Cria o conjunto; o SQL Server externo vem de <see cref="VariavelSqlServer"/>.</summary>
    public ContentoresSgbd()
        : this(Environment.GetEnvironmentVariable(VariavelSqlServer))
    {
    }

    internal ContentoresSgbd(string? sqlServerExterno) =>
        _sqlServerExterno = string.IsNullOrWhiteSpace(sqlServerExterno) ? null : sqlServerExterno;

    /// <summary>Devolve o contentor do SGBD, arrancando-o se for o primeiro pedido.</summary>
    /// <param name="sgbd"><see cref="PostgreSql"/> ou <see cref="SqlServer"/>.</param>
    /// <param name="cancelamento">Cancelamento da espera (não do arranque, que é partilhado).</param>
    /// <returns>O contentor pronto a usar.</returns>
    /// <exception cref="ArgumentException">O SGBD é desconhecido.</exception>
    public Task<ContentorSgbd> ObterAsync(string sgbd, CancellationToken cancelamento = default)
    {
        if (sgbd is not (PostgreSql or SqlServer))
        {
            throw new ArgumentException($"SGBD desconhecido: '{sgbd}'.", nameof(sgbd));
        }

        return AguardarAsync(_contentores.GetOrAdd(sgbd, Iniciar).Value, cancelamento);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        var falhas = new List<Exception>();
        foreach (var entrada in _contentores.Values.Where(e => e.IsValueCreated).Select(e => e.Value))
        {
            try
            {
                // A falha do arranque já foi reportada a quem o pediu.
                await entrada.Arranque.ConfigureAwait(false);
            }
            catch (Exception)
            {
            }

            try
            {
                await entrada.Contentor.DisposeAsync();
            }
            catch (Exception ex)
            {
                falhas.Add(ex);
            }
        }

        if (falhas.Count > 0)
        {
            throw new AggregateException(falhas);
        }
    }

    private static async Task<ContentorSgbd> AguardarAsync((ContentorSgbd Contentor, Task Arranque) entrada, CancellationToken cancelamento)
    {
        await entrada.Arranque.WaitAsync(cancelamento);
        return entrada.Contentor;
    }

    private Lazy<(ContentorSgbd Contentor, Task Arranque)> Iniciar(string sgbd) => new(() =>
    {
        ContentorSgbd contentor = sgbd == PostgreSql ? new ContentorPostgreSql() : new ContentorSqlServer(_sqlServerExterno);
        return (contentor, contentor.IniciarAsync(CancellationToken.None));
    });
}
