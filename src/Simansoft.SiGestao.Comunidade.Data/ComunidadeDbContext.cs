using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.Comunidade.Data;

/// <summary>Contexto de dados da distro Comunidade. Ainda sem módulos.</summary>
/// <param name="opcoes">Opções do contexto.</param>
/// <param name="empresaActual">Empresa do pedido em curso.</param>
/// <param name="contextoAuditoria">Autor e origem da operação em curso.</param>
public sealed class ComunidadeDbContext(DbContextOptions<ComunidadeDbContext> opcoes, EmpresaActual empresaActual, ContextoAuditoria contextoAuditoria)
    : SiGestaoDbContext(opcoes, empresaActual, contextoAuditoria)
{
    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder) => base.OnModelCreating(modelBuilder);
}
