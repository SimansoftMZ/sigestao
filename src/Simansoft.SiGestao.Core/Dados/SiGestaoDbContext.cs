using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Numeracao;

namespace Simansoft.SiGestao.Core.Dados;

/// <summary>Contexto de dados base: configura a <see cref="Empresa"/>, as datas em UTC, a versão e o isolamento entre empresas.
/// A <see cref="Empresa"/> só se grava nova sem empresa activa, só se altera (nome e fuso) com ela própria activa e nunca se apaga.</summary>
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
            e.Property(x => x.Fuso).HasMaxLength(50);
            e.HasIndex(x => new { x.Pais, x.NumeroFiscal }).IsUnique();
        });
        var serie = modelBuilder.EntidadeDeEmpresa<Serie>(this);
        serie.Property(s => s.TipoDocumento).HasMaxLength(5);
        serie.Property(s => s.Codigo).HasMaxLength(10);
        serie.HasIndex([nameof(EntidadeDeEmpresa.EmpresaId), nameof(Serie.TipoDocumento), nameof(Serie.Codigo)], "IX_Serie_Empresa_Tipo_Codigo").IsUnique();
        modelBuilder.EntidadeDeEmpresa<ContadorSerie>(this)
            .ReferenciaDeEmpresa<ContadorSerie, Serie>(c => c.SerieId, DeleteBehavior.Restrict, navegacaoInversa: s => s.Contadores)
            .HasIndex([nameof(EntidadeDeEmpresa.EmpresaId), nameof(ContadorSerie.SerieId), nameof(ContadorSerie.Ano)], "IX_ContadorSerie_Serie_Ano")
            .IsUnique();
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

            if (entrada is { Entity: Serie, State: EntityState.Modified or EntityState.Deleted })
            {
                throw new InvalidOperationException("Uma série de numeração não se altera nem se apaga.");
            }

            if (entrada is { Entity: ContadorSerie, State: EntityState.Deleted })
            {
                throw new InvalidOperationException("Um contador de série não se apaga.");
            }

            if (entrada.Entity is Empresa empresa)
            {
                ValidarEscritaEmpresa(entrada, empresa);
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

    private void ValidarEscritaEmpresa(EntityEntry entrada, Empresa empresa)
    {
        if (entrada.State == EntityState.Added && EmpresaActualId is not null)
        {
            throw new InvalidOperationException("Uma empresa nova grava-se sem empresa activa.");
        }

        if (entrada.State == EntityState.Deleted)
        {
            throw new InvalidOperationException("Uma empresa não se apaga.");
        }

        if (entrada.State != EntityState.Modified)
        {
            return;
        }

        if (EmpresaActualId != empresa.Id)
        {
            throw new InvalidOperationException("Uma empresa só se altera com ela própria activa.");
        }

        if (entrada.Properties.Any(p => p.IsModified && p.Metadata.Name is not (nameof(Empresa.Nome) or nameof(Empresa.Fuso) or nameof(Entidade.Versao))))
        {
            throw new InvalidOperationException("De uma empresa só se alteram o nome e o fuso.");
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

        // O EF recusa mudar o EmpresaId de uma entidade gravada, também pelo valor original, por ser parte da chave alternativa (ADR 0025).
        if ((Guid)empresa.CurrentValue! != activa)
        {
            throw new InvalidOperationException("A entidade não pertence à empresa activa.");
        }
    }
}
