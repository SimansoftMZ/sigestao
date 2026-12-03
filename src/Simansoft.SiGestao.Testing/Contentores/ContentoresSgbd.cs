using System.Collections.Concurrent;
using System.Runtime.InteropServices;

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

    /// <summary>Variável de ambiente com a imagem do PostgreSQL (em branco: <c>postgres:19</c>).</summary>
    public const string VariavelImagemPostgreSql = "SIGESTAO_TESTES_IMAGEM_POSTGRESQL";

    /// <summary>Variável de ambiente com a imagem do SQL Server (em branco: a imagem por omissão da arquitectura).</summary>
    public const string VariavelImagemSqlServer = "SIGESTAO_TESTES_IMAGEM_SQLSERVER";

    private readonly ConcurrentDictionary<string, Lazy<(ContentorSgbd Contentor, Task Arranque)>> _contentores = new();
    private readonly string? _sqlServerExterno;
    private readonly string _imagemPostgreSql;
    private readonly string _imagemSqlServer;

    /// <summary>Cria o conjunto; o SQL Server externo e as imagens vêm de <see cref="VariavelSqlServer"/>, <see cref="VariavelImagemPostgreSql"/> e <see cref="VariavelImagemSqlServer"/>.</summary>
    public ContentoresSgbd()
        : this(
            Environment.GetEnvironmentVariable(VariavelSqlServer),
            Environment.GetEnvironmentVariable(VariavelImagemPostgreSql),
            Environment.GetEnvironmentVariable(VariavelImagemSqlServer))
    {
    }

    internal ContentoresSgbd(string? sqlServerExterno, string? imagemPostgreSql = null, string? imagemSqlServer = null)
    {
        _sqlServerExterno = string.IsNullOrWhiteSpace(sqlServerExterno) ? null : sqlServerExterno;
        _imagemPostgreSql = string.IsNullOrWhiteSpace(imagemPostgreSql) ? "postgres:19" : imagemPostgreSql;
        _imagemSqlServer = string.IsNullOrWhiteSpace(imagemSqlServer) ? ImagemSqlServerPorOmissao(RuntimeInformation.OSArchitecture) : imagemSqlServer;
    }

    internal string ImagemPostgreSql => _imagemPostgreSql;

    internal string ImagemSqlServer => _imagemSqlServer;

    // Em ARM64 o SQL Server não corre em contentor; usa-se o motor do Azure SQL Database, fixo por digest.
    internal static string ImagemSqlServerPorOmissao(Architecture arquitectura) =>
        arquitectura == Architecture.Arm64
            ? "mcr.microsoft.com/mssql/azure-sql-db-server@sha256:2d19877a3d2e3fa1bc189a047513649490dde56e01072c41975c8522f1ae5601"
            : "mcr.microsoft.com/mssql/server:2025-latest";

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
        ContentorSgbd contentor = sgbd == PostgreSql ? new ContentorPostgreSql(_imagemPostgreSql) : new ContentorSqlServer(_sqlServerExterno, _imagemSqlServer);
        return (contentor, contentor.IniciarAsync(CancellationToken.None));
    });
}
