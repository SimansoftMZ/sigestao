using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

using Simansoft.SiGestao.Comunidade.Data;
using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.Comunidade;

/// <summary>Fábrica do contexto em tempo de desenho; o primeiro argumento escolhe o SGBD.</summary>
public sealed class ComunidadeDesignTimeFactory : IDesignTimeDbContextFactory<ComunidadeDbContext>
{
    /// <inheritdoc />
    public ComunidadeDbContext CreateDbContext(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var opcoes = new DbContextOptionsBuilder<ComunidadeDbContext>();
        // Cadeia fictícia: em tempo de desenho não se liga à base.
        Sgbd.Configurar(opcoes, args.FirstOrDefault(), "Server=localhost;Database=sigestao");
        return new ComunidadeDbContext(opcoes.Options, new EmpresaActual(), new ContextoAuditoria(TimeProvider.System));
    }
}
