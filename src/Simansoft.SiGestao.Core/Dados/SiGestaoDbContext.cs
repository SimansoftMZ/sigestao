using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.Core.Dados;

/// <summary>Contexto de dados base: configura a <see cref="Empresa"/>, as datas em UTC, a versão e o isolamento entre empresas.</summary>
[CLSCompliant(false)]
public abstract class SiGestaoDbContext : DbContext
{
    private readonly EmpresaActual _empresaActual;

    /// <summary>Cria o contexto.</summary>
    /// <param name="opcoes">Opções do contexto.</param>
    /// <param name="empresaActual">Empresa do pedido em curso.</param>
    [RequiresUnreferencedCode("O EF Core não é totalmente compatível com a remoção de código (trimming).")]
    [RequiresDynamicCode("O EF Core não é totalmente compatível com NativeAOT.")]
    protected SiGestaoDbContext(DbContextOptions opcoes, EmpresaActual empresaActual)
        : base(opcoes)
    {
        ArgumentNullException.ThrowIfNull(empresaActual);
        _empresaActual = empresaActual;
    }

    /// <summary>Identificador da empresa activa, ou nulo se não houver.</summary>
    public Guid? EmpresaActualId => _empresaActual.Id;

    /// <inheritdoc />
    protected sealed override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
        optionsBuilder.AddInterceptors(IsolamentoInterceptor.Instancia);
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Empresa>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(200);
            e.Property(x => x.Pais).HasMaxLength(2);
            e.Property(x => x.NumeroFiscal).HasMaxLength(20);
            e.HasIndex(x => new { x.Pais, x.NumeroFiscal }).IsUnique();
        });
    }

    /// <inheritdoc />
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcConverter>().HavePrecision(6);
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcConverter>().HavePrecision(6);
    }

    /// <inheritdoc />
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        Preparar();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <inheritdoc />
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        Preparar();
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false);
    }

    private void Preparar()
    {
        ChangeTracker.DetectChanges();
        foreach (var entrada in ChangeTracker.Entries<Entidade>().ToList())
        {
            if (entrada.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            if (entrada.Entity is EntidadeDeEmpresa)
            {
                ValidarEmpresa(entrada);
            }

            var versao = entrada.Property(nameof(Entidade.Versao));
            if (entrada.State == EntityState.Added)
            {
                versao.CurrentValue = 1;
            }
            else if (entrada.State == EntityState.Modified)
            {
                versao.CurrentValue = (int)versao.OriginalValue! + 1;
            }
        }
    }

    private void ValidarEmpresa(EntityEntry entrada)
    {
        var activa = EmpresaActualId
            ?? throw new InvalidOperationException("Não há empresa activa para gravar dados de empresa.");
        var empresa = entrada.Property(nameof(EntidadeDeEmpresa.EmpresaId));
        if (entrada.State == EntityState.Added && (Guid)empresa.CurrentValue! == Guid.Empty)
        {
            empresa.CurrentValue = activa;
        }

        if (entrada.State is EntityState.Modified or EntityState.Deleted)
        {
            if (!Equals(empresa.OriginalValue, empresa.CurrentValue))
            {
                throw new InvalidOperationException("Não é permitido mudar a empresa de uma entidade.");
            }

            if ((Guid)empresa.OriginalValue! != activa)
            {
                throw new InvalidOperationException("A entidade não pertence à empresa activa.");
            }
        }

        if ((Guid)empresa.CurrentValue! != activa)
        {
            throw new InvalidOperationException("A entidade não pertence à empresa activa.");
        }
    }
}
