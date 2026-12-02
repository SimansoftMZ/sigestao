using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using Testcontainers.MsSql;

namespace Simansoft.SiGestao.Testing.Contentores;

internal sealed class ContentorSqlServer : ContentorSgbd
{
    private const string ImagemAzure = "/mssql/azure-sql-db-server";

    private readonly string? _cadeiaExterna;
    private readonly MsSqlContainer? _contentor;
    private readonly object _trinco = new();
    private readonly bool _azureSqlDatabase;

    public ContentorSqlServer(string? cadeiaExterna, string imagem)
    {
        _cadeiaExterna = cadeiaExterna;
        _contentor = cadeiaExterna is null ? Criar(imagem) : null;
        _azureSqlDatabase = _contentor is not null && imagem.Contains(ImagemAzure, StringComparison.Ordinal);
    }

    public override string Sgbd => ContentoresSgbd.SqlServer;

    public override string NovaBase()
    {
        var cadeia = new SqlConnectionStringBuilder(_cadeiaExterna ?? _contentor!.GetConnectionString())
        {
            InitialCatalog = "t" + Guid.NewGuid().ToString("N"),
            TrustServerCertificate = true,
        };

        if (_azureSqlDatabase)
        {
            // O motor do Azure SQL Database falha com CREATE DATABASE em simultâneo: cria-se uma base de cada vez.
            lock (_trinco)
            {
                var baseNova = cadeia.InitialCatalog;
                cadeia.InitialCatalog = "master";
                using (var ligacao = new SqlConnection(cadeia.ConnectionString))
                {
                    ligacao.Open();
                    using var comando = ligacao.CreateCommand();
                    comando.CommandText = $"CREATE DATABASE [{baseNova}]";
                    comando.ExecuteNonQuery();
                }

                // Só se devolve a base quando aceita ligações.
                cadeia.InitialCatalog = baseNova;
                using var ligacaoNova = new SqlConnection(cadeia.ConnectionString);
                ligacaoNova.Open();
            }
        }

        return cadeia.ConnectionString;
    }

    private protected override DbContextOptionsBuilder ConfigurarProvedor(DbContextOptionsBuilder opcoes, string cadeiaLigacao) =>
        opcoes.UseSqlServer(cadeiaLigacao);

    public override ValueTask DisposeAsync() => _contentor?.DisposeAsync() ?? ValueTask.CompletedTask;

    internal override Task IniciarAsync(CancellationToken cancelamento) => _contentor?.StartAsync(cancelamento) ?? Task.CompletedTask;

    private static MsSqlContainer Criar(string imagem)
    {
        var construtor = new MsSqlBuilder(imagem);
        if (imagem.Contains(ImagemAzure, StringComparison.Ordinal))
        {
            // A imagem não tem sqlcmd no PATH: espera-se por uma ligação aceite.
            construtor = construtor.WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new EsperaPorLigacao()));
        }

        return construtor.Build();
    }

    private sealed class EsperaPorLigacao : IWaitUntil
    {
        public async Task<bool> UntilAsync(IContainer container)
        {
            try
            {
                var cadeia = ((MsSqlContainer)container).GetConnectionString();
                var ligacao = new SqlConnection(new SqlConnectionStringBuilder(cadeia) { TrustServerCertificate = true, ConnectTimeout = 2 }.ConnectionString);
                await using (ligacao)
                {
                    await ligacao.OpenAsync();
                }

                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return false;
            }
        }
    }
}
