using System.Runtime.InteropServices;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using Testcontainers.MsSql;

namespace Simansoft.SiGestao.Testing.Contentores;

internal sealed class ContentorSqlServer : ContentorSgbd
{
    private readonly MsSqlContainer _contentor = Criar();

    public override string Sgbd => ContentoresSgbd.SqlServer;

    public override string NovaBase() =>
        new SqlConnectionStringBuilder(_contentor.GetConnectionString())
        {
            InitialCatalog = "t" + Guid.NewGuid().ToString("N"),
            TrustServerCertificate = true,
        }.ConnectionString;

    private protected override DbContextOptionsBuilder ConfigurarProvedor(DbContextOptionsBuilder opcoes, string cadeiaLigacao) =>
        opcoes.UseSqlServer(cadeiaLigacao);

    public override ValueTask DisposeAsync() => _contentor.DisposeAsync();

    internal override Task IniciarAsync(CancellationToken cancelamento) => _contentor.StartAsync(cancelamento);

    private static MsSqlContainer Criar()
    {
        if (RuntimeInformation.OSArchitecture != Architecture.Arm64)
        {
            return new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-latest").Build();
        }

        // O Azure SQL Edge não tem sqlcmd: espera-se por uma ligação aceite.
        return new MsSqlBuilder("mcr.microsoft.com/azure-sql-edge")
            .WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new EsperaPorLigacao()))
            .Build();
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
