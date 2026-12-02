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

    public ContentorSqlServer(string? cadeiaExterna, string imagem)
    {
        _cadeiaExterna = cadeiaExterna;
        _contentor = cadeiaExterna is null ? Criar(imagem) : null;
    }

    public override string Sgbd => ContentoresSgbd.SqlServer;

    public override string NovaBase() =>
        new SqlConnectionStringBuilder(_cadeiaExterna ?? _contentor!.GetConnectionString())
        {
            InitialCatalog = "t" + Guid.NewGuid().ToString("N"),
            TrustServerCertificate = true,
        }.ConnectionString;

    private protected override DbContextOptionsBuilder ConfigurarProvedor(DbContextOptionsBuilder opcoes, string cadeiaLigacao) =>
        opcoes.UseSqlServer(cadeiaLigacao);

    public override ValueTask DisposeAsync() => _contentor?.DisposeAsync() ?? ValueTask.CompletedTask;

    internal override async Task IniciarAsync(CancellationToken cancelamento)
    {
        if (_contentor is null)
        {
            return;
        }

        await _contentor.StartAsync(cancelamento);

        // A primeira CREATE DATABASE a frio no motor do Azure SQL Database falha (42019) se concorrer com outras.
        if (_contentor.Image.FullName.Contains(ImagemAzure, StringComparison.Ordinal))
        {
            // ADO.NET e não EnsureCreatedAsync: este exige geração de código em tempo de execução (IL3050).
            var cadeia = new SqlConnectionStringBuilder(NovaBase());
            var baseNova = cadeia.InitialCatalog;
            cadeia.InitialCatalog = "master";
            await using var ligacao = new SqlConnection(cadeia.ConnectionString);
            await ligacao.OpenAsync(cancelamento);
            await using var comando = ligacao.CreateCommand();
            comando.CommandText = $"CREATE DATABASE [{baseNova}]";
            await comando.ExecuteNonQueryAsync(cancelamento);

            // Só se dá o motor como pronto quando a base nova aceita ligações.
            cadeia.InitialCatalog = baseNova;
            await using var ligacaoNova = new SqlConnection(cadeia.ConnectionString);
            await ligacaoNova.OpenAsync(cancelamento);
        }
    }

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
