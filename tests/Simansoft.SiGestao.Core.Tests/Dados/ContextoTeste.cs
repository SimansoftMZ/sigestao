using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.Core.Tests.Dados;

public sealed class ContextoTeste(DbContextOptions<ContextoTeste> opcoes, EmpresaActual empresaActual, ContextoAuditoria contextoAuditoria)
    : SiGestaoDbContext(opcoes, empresaActual, contextoAuditoria)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.EntidadeDeEmpresa<LinhaTeste>(this)
            .ReferenciaDeEmpresa(l => l.RegistoId, DeleteBehavior.Cascade, l => l.Registo)
            .ReferenciaDeEmpresa<LinhaTeste, RegistoTeste>(l => l.RegistoOpcionalId, DeleteBehavior.ClientSetNull)
            .HasIndex(["EmpresaId", "RegistoOpcionalId", "RegistoId"], "IX_LinhaTeste_Cobertura");
        modelBuilder.EntidadeDeEmpresa<RegistoTeste>(this)
            .Property(e => e.Descricao).HasMaxLength(100);
        var fora = modelBuilder.EntidadeDeEmpresa<RegistoFora>(this)
            .ForaDaAuditoria()
            .ReferenciaDeEmpresa<RegistoFora, RegistoTeste>(r => r.RegistoId, DeleteBehavior.ClientSetNull);
        fora.Property(r => r.Descricao).HasMaxLength(100);
    }
}
