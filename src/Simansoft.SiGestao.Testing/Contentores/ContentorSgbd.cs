using Microsoft.EntityFrameworkCore;

namespace Simansoft.SiGestao.Testing.Contentores;

/// <summary>Contentor de um SGBD, partilhado pelas classes de testes; cada uma usa a sua base.</summary>
public abstract class ContentorSgbd : IAsyncDisposable
{
    private protected ContentorSgbd()
    {
    }

    /// <summary>Nome do SGBD (<see cref="ContentoresSgbd.PostgreSql"/> ou <see cref="ContentoresSgbd.SqlServer"/>).</summary>
    public abstract string Sgbd { get; }

    /// <summary>Cadeia de ligação para uma base com nome único; o EF cria-a, ou o contentor já a cria vazia (Azure SQL Database).</summary>
    /// <returns>A cadeia de ligação.</returns>
    public abstract string NovaBase();

    /// <summary>Configura o provedor do SGBD nas opções do contexto.</summary>
    /// <param name="opcoes">Opções a configurar.</param>
    /// <param name="cadeiaLigacao">Cadeia devolvida por <see cref="NovaBase"/>.</param>
    /// <returns>As mesmas opções, para encadear.</returns>
    [CLSCompliant(false)]
    public DbContextOptionsBuilder Configurar(DbContextOptionsBuilder opcoes, string cadeiaLigacao) =>
        ConfigurarProvedor(opcoes, cadeiaLigacao);

    /// <summary>Configura o provedor do SGBD nas opções tipadas do contexto.</summary>
    /// <typeparam name="TContext">Tipo do contexto.</typeparam>
    /// <param name="opcoes">Opções a configurar.</param>
    /// <param name="cadeiaLigacao">Cadeia devolvida por <see cref="NovaBase"/>.</param>
    /// <returns>As mesmas opções, para encadear.</returns>
    [CLSCompliant(false)]
    public DbContextOptionsBuilder<TContext> Configurar<TContext>(DbContextOptionsBuilder<TContext> opcoes, string cadeiaLigacao)
        where TContext : DbContext
    {
        ConfigurarProvedor(opcoes, cadeiaLigacao);
        return opcoes;
    }

    /// <inheritdoc />
    public abstract ValueTask DisposeAsync();

    private protected abstract DbContextOptionsBuilder ConfigurarProvedor(DbContextOptionsBuilder opcoes, string cadeiaLigacao);

    /// <summary>Arranca o contentor.</summary>
    /// <param name="cancelamento">Cancelamento.</param>
    /// <returns>A tarefa de arranque.</returns>
    internal abstract Task IniciarAsync(CancellationToken cancelamento);
}
