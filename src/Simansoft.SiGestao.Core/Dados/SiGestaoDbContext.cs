using System.Diagnostics.CodeAnalysis;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Core.Numeracao;

namespace Simansoft.SiGestao.Core.Dados;

/// <summary>Contexto de dados base: configura a <see cref="Empresa"/>, a numeração, a identidade (utilizadores, perfis, permissões, acessos e convites), as formas de entrar (chaves de acesso e logins externos), a auditoria, as datas em UTC, a versão e o isolamento entre empresas.
/// A <see cref="Empresa"/> só se grava nova sem empresa activa, só se altera (nome e fuso) com ela própria activa e nunca se apaga.
/// O perfil Administrador não se altera nem se apaga, e só se cria com o nome «Administrador».
/// Um registo de auditoria não se altera nem se apaga.
/// Cada gravação acrescenta, na mesma transacção, um <see cref="RegistoAuditoria"/> por entidade auditada.</summary>
[CLSCompliant(false)]
public abstract class SiGestaoDbContext : DbContext
{
    private readonly EmpresaActual _empresaActual;

    private readonly ContextoAuditoria _contextoAuditoria;

    /// <summary>Cria o contexto.</summary>
    /// <param name="opcoes">Opções do contexto.</param>
    /// <param name="empresaActual">Empresa do pedido em curso.</param>
    /// <param name="contextoAuditoria">Autor e origem da operação em curso.</param>
    [RequiresUnreferencedCode("O EF Core não é totalmente compatível com a remoção de código (trimming).")]
    [RequiresDynamicCode("O EF Core não é totalmente compatível com NativeAOT.")]
    protected SiGestaoDbContext(DbContextOptions opcoes, EmpresaActual empresaActual, ContextoAuditoria contextoAuditoria)
        : base(opcoes)
    {
        ArgumentNullException.ThrowIfNull(empresaActual);
        ArgumentNullException.ThrowIfNull(contextoAuditoria);
        _empresaActual = empresaActual;
        _contextoAuditoria = contextoAuditoria;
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
            e.Property(x => x.Id).ValueGeneratedNever();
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
            .ForaDaAuditoria()
            .ReferenciaDeEmpresa<ContadorSerie, Serie>(c => c.SerieId, DeleteBehavior.Restrict, navegacaoInversa: s => s.Contadores)
            .HasIndex([nameof(EntidadeDeEmpresa.EmpresaId), nameof(ContadorSerie.SerieId), nameof(ContadorSerie.Ano)], "IX_ContadorSerie_Serie_Ano")
            .IsUnique();
        modelBuilder.Entity<Utilizador>(u =>
        {
            u.Property(x => x.Id).ValueGeneratedNever();
            u.Property(x => x.Nome).HasMaxLength(200);
            u.Property(x => x.Email).HasMaxLength(256);
            u.Property(x => x.EmailNormalizado).HasMaxLength(256);
            u.Property(x => x.HashPalavraPasse).HasMaxLength(500).OcultoNaAuditoria();
            u.Property(x => x.CarimboSeguranca).HasMaxLength(100).OcultoNaAuditoria();
            u.Property(x => x.TentativasFalhadas).ForaDaAuditoria();
            u.Property(x => x.BloqueadoAte).ForaDaAuditoria();
            u.HasIndex(x => x.EmailNormalizado, "IX_Utilizador_EmailNormalizado").IsUnique();
        });
        var perfil = modelBuilder.EntidadeDeEmpresa<Perfil>(this);
        perfil.Property(p => p.Nome).HasMaxLength(100);
        perfil.HasIndex([nameof(EntidadeDeEmpresa.EmpresaId), nameof(Perfil.Nome)], "IX_Perfil_EmpresaId_Nome").IsUnique();
        var permissao = modelBuilder.EntidadeDeEmpresa<PerfilPermissao>(this)
            .ReferenciaDeEmpresa<PerfilPermissao, Perfil>(p => p.PerfilId, DeleteBehavior.Cascade, navegacaoInversa: p => p.Permissoes);
        permissao.Property(p => p.Permissao).HasMaxLength(100);
        permissao.HasIndex([nameof(EntidadeDeEmpresa.EmpresaId), nameof(PerfilPermissao.PerfilId), nameof(PerfilPermissao.Permissao)], "IX_PerfilPermissao_PerfilPerm").IsUnique();
        var acesso = modelBuilder.EntidadeDeEmpresa<Acesso>(this)
            .ReferenciaDeEmpresa<Acesso, Perfil>(a => a.PerfilId, DeleteBehavior.Restrict);
        acesso.Property(a => a.UtilizadorId).AfectaUtilizador();
        acesso.HasOne<Utilizador>().WithMany().HasForeignKey(a => a.UtilizadorId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Acesso_Utilizador");
        acesso.HasIndex([nameof(EntidadeDeEmpresa.EmpresaId), nameof(Acesso.UtilizadorId)], "IX_Acesso_Empresa_Utilizador").IsUnique();
        var convite = modelBuilder.EntidadeDeEmpresa<Convite>(this)
            .ReferenciaDeEmpresa<Convite, Perfil>(c => c.PerfilId, DeleteBehavior.ClientSetNull);
        convite.Property(c => c.Email).HasMaxLength(256);
        convite.Property(c => c.EmailNormalizado).HasMaxLength(256);
        convite.HasOne<Utilizador>().WithMany().HasForeignKey(c => c.ConvidadoPorId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Convite_ConvidadoPor");
        convite.HasIndex([nameof(EntidadeDeEmpresa.EmpresaId), nameof(Convite.EmailNormalizado)], "IX_Convite_Empresa_Email");
        modelBuilder.Entity<ChaveAcesso>(c =>
        {
            c.Property(x => x.Id).ValueGeneratedNever();
            c.Property(x => x.CredencialId).HasMaxLength(1024);
            c.Property(x => x.Aaguid).HasMaxLength(16);
            c.Property(x => x.Transportes).HasMaxLength(200);
            c.Property(x => x.Nome).HasMaxLength(100);
            c.Property(x => x.UtilizadorId).AfectaUtilizador();
            c.Property(x => x.Contador).ForaDaAuditoria();
            c.Property(x => x.UltimaUtilizacaoEm).ForaDaAuditoria();
            c.HasOne<Utilizador>().WithMany().HasForeignKey(x => x.UtilizadorId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_ChaveAcesso_Utilizador");
            c.HasIndex(x => x.CredencialId, "IX_ChaveAcesso_CredencialId").IsUnique();
        });
        modelBuilder.Entity<LoginExterno>(l =>
        {
            l.Property(x => x.Id).ValueGeneratedNever();
            l.Property(x => x.Fornecedor).HasMaxLength(20);
            l.Property(x => x.ChaveFornecedor).HasMaxLength(1024);
            l.Property(x => x.Email).HasMaxLength(256);
            l.Property(x => x.UtilizadorId).AfectaUtilizador();
            l.Property(x => x.UltimaUtilizacaoEm).ForaDaAuditoria();
            l.HasOne<Utilizador>().WithMany().HasForeignKey(x => x.UtilizadorId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_LoginExterno_Utilizador");
            l.HasIndex(x => new { x.Fornecedor, x.ChaveFornecedor }, "IX_LoginExterno_Chave").IsUnique();
        });
        modelBuilder.Entity<RegistoAuditoria>(r =>
        {
            r.Property(x => x.Id).ValueGeneratedNever();
            r.Property(x => x.Origem).HasMaxLength(20);
            r.Property(x => x.Ip).HasMaxLength(45);
            r.Property(x => x.Accao).HasMaxLength(100);
            r.Property(x => x.Entidade).HasMaxLength(100);
            r.Property(x => x.Dados).TextoLivre();
            r.HasIndex(x => new { x.EmpresaId, x.Momento }, "IX_RegAud_Empresa_Momento");
            r.HasIndex(x => new { x.AfectadoId, x.Momento }, "IX_RegAud_Afectado_Momento");
            r.HasIndex(x => x.EntidadeId, "IX_RegAud_Entidade");
            r.HasQueryFilter(ModeloExtensions.FiltroEmpresa, x => x.EmpresaId == EmpresaActualId);
            r.ForaDaAuditoria();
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
        try
        {
            Preparar();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }
        finally
        {
            LargarRegistos();
        }
    }

    /// <inheritdoc />
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        try
        {
            Preparar();
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            LargarRegistos();
        }
    }

    private void Preparar()
    {
        ChangeTracker.DetectChanges();

        // Sem isto, os dependentes carregados depois do Remove só são marcados dentro do base.SaveChanges, depois das regras e da captura.
        ChangeTracker.CascadeChanges();
        var entradas = ChangeTracker.Entries<Entidade>().ToList();
        foreach (var entrada in entradas)
        {
            if (entrada.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            if (entrada is { Entity: Serie, State: EntityState.Modified or EntityState.Deleted })
            {
                throw new InvalidOperationException("Uma série de numeração não se altera nem se apaga.");
            }

            if (entrada is { Entity: RegistoAuditoria, State: EntityState.Modified or EntityState.Deleted })
            {
                throw new InvalidOperationException("Um registo de auditoria não se altera nem se apaga.");
            }

            if (entrada is { Entity: ContadorSerie, State: EntityState.Deleted })
            {
                throw new InvalidOperationException("Um contador de série não se apaga.");
            }

            if (entrada is { Entity: Perfil, State: EntityState.Modified or EntityState.Deleted }
                && ((bool)entrada.Property(nameof(Perfil.Administrador)).OriginalValue!
                    || (bool)entrada.Property(nameof(Perfil.Administrador)).CurrentValue!))
            {
                throw new InvalidOperationException("O perfil Administrador não se altera nem se apaga.");
            }

            if (entrada is { Entity: Perfil novo, State: EntityState.Added }
                && (bool)entrada.Property(nameof(Perfil.Administrador)).CurrentValue!
                && !string.Equals(novo.Nome, "Administrador", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("O perfil Administrador só se cria com o nome «Administrador».");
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

        // Só depois de todas passarem nas regras, e já com o EmpresaId preenchido.
        CapturaAuditoria.Registar(this, _contextoAuditoria, entradas);
        _contextoAuditoria.MarcarGravacao();
    }

    // Um registo ainda por gravar (gravação falhada ou sem aceitar as alterações) volta a ser capturado na seguinte.
    // Os alterados e apagados ficam, para serem recusados.
    private void LargarRegistos()
    {
        foreach (var entrada in ChangeTracker.Entries<RegistoAuditoria>().Where(e => e.State == EntityState.Added).ToList())
        {
            entrada.State = EntityState.Detached;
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
