using Microsoft.EntityFrameworkCore;

using Npgsql;

using Testcontainers.PostgreSql;

namespace Simansoft.SiGestao.Testing.Contentores;

internal sealed class ContentorPostgreSql : ContentorSgbd
{
    private readonly PostgreSqlContainer _contentor;

    public ContentorPostgreSql(string imagem) => _contentor = new PostgreSqlBuilder(imagem).Build();

    public override string Sgbd => ContentoresSgbd.PostgreSql;

    public override string NovaBase() =>
        new NpgsqlConnectionStringBuilder(_contentor.GetConnectionString()) { Database = "t" + Guid.NewGuid().ToString("N") }
            .ConnectionString;

    private protected override DbContextOptionsBuilder ConfigurarProvedor(DbContextOptionsBuilder opcoes, string cadeiaLigacao) =>
        opcoes.UseNpgsql(cadeiaLigacao);

    public override ValueTask DisposeAsync() => _contentor.DisposeAsync();

    internal override Task IniciarAsync(CancellationToken cancelamento) => _contentor.StartAsync(cancelamento);
}
