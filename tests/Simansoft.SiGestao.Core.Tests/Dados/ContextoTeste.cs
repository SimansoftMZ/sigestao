using Microsoft.EntityFrameworkCore;

using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.Core.Tests.Dados;

public sealed class ContextoTeste(DbContextOptions<ContextoTeste> opcoes, EmpresaActual empresaActual)
    : SiGestaoDbContext(opcoes, empresaActual)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.EntidadeDeEmpresa<RegistoTeste>(this)
            .Property(e => e.Descricao).HasMaxLength(100);
    }
}
