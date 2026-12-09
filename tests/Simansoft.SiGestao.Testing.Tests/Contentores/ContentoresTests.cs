using System.Runtime.InteropServices;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using Npgsql;

using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Testing.Tests.Contentores;

public class ContentoresTests(ContentoresSgbd contentores)
{
    public class Item
    {
        public Guid Id { get; set; }
    }

    private sealed class MinimoContext(DbContextOptions<MinimoContext> opcoes) : DbContext(opcoes)
    {
        public DbSet<Item> Itens => Set<Item>();
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task NovaBase_Sgbd_CriaBaseNoMotorEsperado(string sgbd)
    {
        var contentor = await contentores.ObterAsync(sgbd, TestContext.Current.CancellationToken);
        var opcoes = contentor.Configurar(new DbContextOptionsBuilder<MinimoContext>(), contentor.NovaBase());
        await using var contexto = new MinimoContext(opcoes.Options);

        await contexto.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);

        Assert.True(await contexto.Database.CanConnectAsync(TestContext.Current.CancellationToken));
        var externo = sgbd == ContentoresSgbd.SqlServer
            && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ContentoresSgbd.VariavelSqlServer));
        if (externo)
        {
            return;
        }

        // Só o PostgreSQL e o SQL Server 2025 em contentor têm versão estável; o Azure SQL Database (pré-visualização) só liga.
        var prefixo = sgbd == ContentoresSgbd.PostgreSql
            ? VersaoPostgreSql(contentores.ImagemPostgreSql)
            : contentores.ImagemSqlServer.StartsWith("mcr.microsoft.com/mssql/server:2025", StringComparison.Ordinal) ? "17." : null;
        if (prefixo is null)
        {
            return;
        }

        await contexto.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);
        Assert.StartsWith(prefixo, contexto.Database.GetDbConnection().ServerVersion);
    }

    // Só contam os dígitos iniciais da etiqueta: «postgres:18-alpine» dá «18»; sem dígitos («latest»), não se compara a versão.
    private static string? VersaoPostgreSql(string imagem)
    {
        if (!imagem.StartsWith("postgres:", StringComparison.Ordinal))
        {
            return null;
        }

        var digitos = string.Concat(imagem["postgres:".Length..].TakeWhile(char.IsAsciiDigit));
        return digitos.Length > 0 ? digitos : null;
    }

    [Theory]
    [InlineData("postgres:19", "19")]
    [InlineData("postgres:18.1", "18")]
    [InlineData("postgres:18-alpine", "18")]
    [InlineData("postgres:latest", null)]
    [InlineData("registo/postgres:18", null)]
    public void VersaoPostgreSql_Imagem_DevolveDigitosIniciaisDaEtiqueta(string imagem, string? esperada) =>
        Assert.Equal(esperada, VersaoPostgreSql(imagem));

    // Cada NovaBase() tem a sua cadeia de ligação; com pool, as ligações livres de cada base ficavam abertas no servidor.
    [Fact]
    [Trait("Sgbd", ContentoresSgbd.PostgreSql)]
    public async Task NovaBase_PostgreSqlDepoisDeUsada_NaoDeixaLigacoesAbertas()
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(ContentoresSgbd.PostgreSql, ct);
        var cadeia = new NpgsqlConnectionStringBuilder(contentor.NovaBase());
        var opcoes = contentor.Configurar(new DbContextOptionsBuilder<MinimoContext>(), cadeia.ConnectionString);
        await using (var contexto = new MinimoContext(opcoes.Options))
        {
            await contexto.Database.EnsureCreatedAsync(ct);
        }

        var nome = cadeia.Database;
        cadeia.Database = "postgres";
        await using var ligacao = new NpgsqlConnection(cadeia.ConnectionString);
        await ligacao.OpenAsync(ct);
        await using var comando = new NpgsqlCommand("SELECT count(*) FROM pg_stat_activity WHERE datname = $1", ligacao);
        comando.Parameters.Add(new NpgsqlParameter { Value = nome });

        // O servidor termina o processo da ligação pouco depois de o cliente a fechar: espera até 5 s.
        var abertas = -1L;
        for (var tentativa = 0; tentativa < 50 && abertas != 0; tentativa++)
        {
            await Task.Delay(100, ct);
            abertas = (long)(await comando.ExecuteScalarAsync(ct))!;
        }

        Assert.Equal(0, abertas);
    }

    [Fact]
    [Trait("Sgbd", ContentoresSgbd.PostgreSql)]
    public async Task PostgreSql_MaxConnections_DefinidoEmQuinhentas()
    {
        var contentor = await contentores.ObterAsync(ContentoresSgbd.PostgreSql, TestContext.Current.CancellationToken);
        var opcoes = contentor.Configurar(new DbContextOptionsBuilder<MinimoContext>(), contentor.NovaBase());
        await using var contexto = new MinimoContext(opcoes.Options);
        await contexto.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        await contexto.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);

        await using var comando = contexto.Database.GetDbConnection().CreateCommand();
        comando.CommandText = "SHOW max_connections";
        var valor = (string?)await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken);

        Assert.Equal("500", valor);
    }

    [Fact]
    public async Task Construtor_ImagensIndicadas_UsaAsImagens()
    {
        await using var novos = new ContentoresSgbd(null, "postgres:18", "registo/sqlserver@sha256:abc");

        Assert.Equal("postgres:18", novos.ImagemPostgreSql);
        Assert.Equal("registo/sqlserver@sha256:abc", novos.ImagemSqlServer);
    }

    [Fact]
    public async Task Construtor_ImagensEmBranco_UsaImagensPorOmissao()
    {
        await using var novos = new ContentoresSgbd(null, "", "  ");

        Assert.Equal("postgres:19", novos.ImagemPostgreSql);

        // Prova que o valor em branco conta como não indicado; qual é a imagem, prova-o ImagemSqlServerPorOmissao_Arquitectura_DevolveImagemEsperada.
        Assert.Equal(ContentoresSgbd.ImagemSqlServerPorOmissao(RuntimeInformation.OSArchitecture), novos.ImagemSqlServer);
    }

    [Theory]
    [InlineData(Architecture.Arm64, "mcr.microsoft.com/mssql/azure-sql-db-server@sha256:2d19877a3d2e3fa1bc189a047513649490dde56e01072c41975c8522f1ae5601")]
    [InlineData(Architecture.X64, "mcr.microsoft.com/mssql/server:2025-latest")]
    public void ImagemSqlServerPorOmissao_Arquitectura_DevolveImagemEsperada(Architecture arquitectura, string esperada) =>
        Assert.Equal(esperada, ContentoresSgbd.ImagemSqlServerPorOmissao(arquitectura));

    [Fact]
    public async Task ObterAsync_SqlServerExterno_UsaInstanciaSemContentor()
    {
        await using var externos = new ContentoresSgbd("Server=instancia-externa;Integrated Security=true");

        var contentor = await externos.ObterAsync(ContentoresSgbd.SqlServer, TestContext.Current.CancellationToken);
        var primeira = new SqlConnectionStringBuilder(contentor.NovaBase());
        var segunda = new SqlConnectionStringBuilder(contentor.NovaBase());

        Assert.Equal(ContentoresSgbd.SqlServer, contentor.Sgbd);
        Assert.Equal("instancia-externa", primeira.DataSource);
        Assert.Equal("instancia-externa", segunda.DataSource);
        Assert.True(primeira.IntegratedSecurity);
        Assert.True(segunda.IntegratedSecurity);
        Assert.StartsWith("t", primeira.InitialCatalog);
        Assert.StartsWith("t", segunda.InitialCatalog);
        Assert.NotEqual(primeira.InitialCatalog, segunda.InitialCatalog);
    }

    [Fact]
    public async Task ObterAsync_SgbdDesconhecido_LancaArgumentException()
    {
        await using var novos = new ContentoresSgbd();
        Task<ContentorSgbd>? tarefa = null;

        Assert.Throws<ArgumentException>(() =>
        {
            tarefa = novos.ObterAsync("Oracle", TestContext.Current.CancellationToken);
        });

        Assert.Null(tarefa);
    }
}
