using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Comunidade.Data;
using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.Comunidade;

/// <summary>Comandos do executável da Comunidade.</summary>
public static class Comandos
{
    /// <summary>Executa o comando indicado em <paramref name="args"/>.</summary>
    /// <param name="args">Argumentos: <c>migrar</c>, ou nenhum para arrancar o host web.</param>
    /// <param name="saida">Saída normal.</param>
    /// <param name="erro">Saída de erro.</param>
    /// <returns>Zero se correu bem; caso contrário, o código de erro.</returns>
    public static async Task<int> ExecutarAsync(string[] args, TextWriter saida, TextWriter erro)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(saida);
        ArgumentNullException.ThrowIfNull(erro);

        var migrar = args.Length > 0 && args[0] == "migrar";
        if (args.Length > 0 && !migrar && !args[0].StartsWith("--", StringComparison.Ordinal))
        {
            await erro.WriteLineAsync($"Comando desconhecido '{args[0]}'. Comandos válidos: migrar.");
            return 1;
        }

        var builder = WebApplication.CreateBuilder(args);
        var sgbd = builder.Configuration["Sgbd"];
        var cadeia = builder.Configuration["ConnectionStrings:SiGestao"];
        if (sgbd is not (Sgbd.PostgreSql or Sgbd.SqlServer))
        {
            await erro.WriteLineAsync(Sgbd.Invalido);
            return 1;
        }

        if (string.IsNullOrWhiteSpace(cadeia))
        {
            await erro.WriteLineAsync("Falta a cadeia de ligação 'ConnectionStrings:SiGestao'.");
            return 1;
        }

        builder.Services.AddScoped<EmpresaActual>();
        builder.Services.AddDbContext<ComunidadeDbContext>(o => Sgbd.Configurar(o, sgbd, cadeia));
        await using var app = builder.Build();

        if (!migrar)
        {
            await app.RunAsync();
            return 0;
        }

        using var ambito = app.Services.CreateScope();
        await ambito.ServiceProvider.GetRequiredService<ComunidadeDbContext>().Database.MigrateAsync();
        await saida.WriteLineAsync("Migrações aplicadas.");
        return 0;
    }
}
