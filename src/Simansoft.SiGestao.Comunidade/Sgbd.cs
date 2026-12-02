using Microsoft.EntityFrameworkCore;

namespace Simansoft.SiGestao.Comunidade;

/// <summary>Escolha do SGBD e do projecto de migrações respectivo.</summary>
public static class Sgbd
{
    /// <summary>Valor de configuração do PostgreSQL.</summary>
    public const string PostgreSql = "PostgreSql";

    /// <summary>Valor de configuração do SQL Server.</summary>
    public const string SqlServer = "SqlServer";

    /// <summary>Mensagem de SGBD inválido.</summary>
    internal const string Invalido = "SGBD inválido ou em falta: use 'PostgreSql' ou 'SqlServer'.";

    /// <summary>Configura o provedor e o projecto de migrações do SGBD indicado.</summary>
    /// <param name="opcoes">Opções a configurar.</param>
    /// <param name="sgbd"><see cref="PostgreSql"/> ou <see cref="SqlServer"/>.</param>
    /// <param name="cadeiaLigacao">Cadeia de ligação.</param>
    public static void Configurar(DbContextOptionsBuilder opcoes, string? sgbd, string? cadeiaLigacao)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        switch (sgbd)
        {
            case PostgreSql:
                opcoes.UseNpgsql(cadeiaLigacao, o => o.MigrationsAssembly("Simansoft.SiGestao.Comunidade.Migrations.PostgreSql"));
                break;
            case SqlServer:
                opcoes.UseSqlServer(cadeiaLigacao, o => o.MigrationsAssembly("Simansoft.SiGestao.Comunidade.Migrations.SqlServer"));
                break;
            default:
                throw new ArgumentException(Invalido, nameof(sgbd));
        }
    }
}
