using Microsoft.EntityFrameworkCore;

using Npgsql;

using Testcontainers.PostgreSql;

namespace Simansoft.SiGestao.Testing.Contentores;

internal sealed class ContentorPostgreSql : ContentorSgbd
{
    private readonly PostgreSqlContainer _contentor;

    // Margem para testes com muitas ligações em simultâneo; o limite por omissão é 100.
    public ContentorPostgreSql(string imagem) =>
        _contentor = new PostgreSqlBuilder(imagem).WithCommand("-c", "max_connections=500").Build();

    public override string Sgbd => ContentoresSgbd.PostgreSql;

    // Sem pool: o Npgsql cria um pool por cadeia, e as ligações livres de cada base ficariam abertas no servidor até 300 s.
    public override string NovaBase() =>
        new NpgsqlConnectionStringBuilder(_contentor.GetConnectionString()) { Database = "t" + Guid.NewGuid().ToString("N"), Pooling = false }
            .ConnectionString;

    private protected override DbContextOptionsBuilder ConfigurarProvedor(DbContextOptionsBuilder opcoes, string cadeiaLigacao) =>
        opcoes.UseNpgsql(cadeiaLigacao);

    public override ValueTask DisposeAsync() => _contentor.DisposeAsync();

    internal override Task IniciarAsync(CancellationToken cancelamento) => _contentor.StartAsync(cancelamento);
}
