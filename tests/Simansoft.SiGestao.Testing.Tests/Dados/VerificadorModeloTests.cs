using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Testing.Dados;

namespace Simansoft.SiGestao.Testing.Tests.Dados;

public class VerificadorModeloTests
{
    public class Cliente
    {
        public Guid Id { get; set; }
        public string Nome { get; set; } = "";
        public string Notas { get; set; } = "";
        public decimal Saldo { get; set; }
        public int Contagem { get; set; }
        public byte[] Carimbo { get; set; } = [];
    }

    public class Pedido
    {
        public Guid Id { get; set; }
        public Guid ClienteId { get; set; }
        public Cliente? Cliente { get; set; }
    }

    public enum Estado
    {
        Aberto,
        Fechado,
    }

    public class ComDecimalNulo
    {
        public Guid Id { get; set; }
        public decimal? Valor { get; set; }
    }

    public readonly record struct Preco(decimal Valor);

    public class ComPreco
    {
        public Guid Id { get; set; }
        public Preco Preco { get; set; }
    }

    public class ComEstado
    {
        public Guid Id { get; set; }
        public Estado Estado { get; set; }
    }

    public class Morada
    {
        public string Rua { get; set; } = "";
    }

    public class ComMorada
    {
        public Guid Id { get; set; }
        public Morada Morada { get; set; } = new();
    }

    public class Nota
    {
        public string Texto { get; set; } = "";
    }

    public class ComTextoLivre
    {
        public Guid Id { get; set; }
        public string? Resumo { get; set; }
        public Nota Nota { get; set; } = new();
    }

    public class Factura : EntidadeDeEmpresa;

    public class Linha : EntidadeDeEmpresa
    {
        public Guid FacturaId { get; set; }
        public Factura? Factura { get; set; }
        public Guid? FacturaOrigemId { get; set; }
    }

    private sealed class ContextoDeTeste(Action<ModelBuilder> configurar) : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder opcoes) =>
            opcoes.UseSqlServer("Server=.;Database=nao_existe").EnableServiceProviderCaching(false);

        protected override void OnModelCreating(ModelBuilder modelo) => configurar(modelo);
    }

    private static IReadOnlyList<string> Verificar(Action<ModelBuilder> configurar)
    {
        using var contexto = new ContextoDeTeste(configurar);
        return VerificadorModelo.Verificar(contexto.GetService<IDesignTimeModel>().Model);
    }

    private static void ClienteConforme(ModelBuilder modelo, Action<EntityTypeBuilder<Cliente>>? extra = null)
    {
        var c = modelo.Entity<Cliente>();
        c.Property(x => x.Nome).HasMaxLength(50);
        c.Property(x => x.Notas).TextoLivre();
        c.Property(x => x.Saldo).HasPrecision(18, 2);
        extra?.Invoke(c);
    }

    [Fact]
    public void Verificar_ModeloConforme_ListaVazia()
    {
        var violacoes = Verificar(m =>
        {
            ClienteConforme(m);
            var t = m.Entity<ComTextoLivre>();
            t.Property(x => x.Resumo).TextoLivre();
            t.ComplexProperty(x => x.Nota).Property(n => n.Texto).TextoLivre();
            m.Entity<Factura>().HasQueryFilter(ModeloExtensions.FiltroEmpresa, f => f.EmpresaId != Guid.Empty);
            m.Entity<Linha>().HasQueryFilter(ModeloExtensions.FiltroEmpresa, l => l.EmpresaId != Guid.Empty)
                .ReferenciaDeEmpresa(l => l.FacturaId, DeleteBehavior.Cascade, l => l.Factura);
        });

        Assert.Empty(violacoes);
    }

    [Theory]
    [InlineData("simples")]
    [InlineData("posição trocada")]
    public void Verificar_ChaveEstrangeiraEntreEmpresasSemEmpresaId_UmaViolacao(string tipo)
    {
        var violacoes = Verificar(m =>
        {
            m.Entity<Factura>().HasQueryFilter(ModeloExtensions.FiltroEmpresa, f => f.EmpresaId != Guid.Empty);
            var linha = m.Entity<Linha>();
            linha.HasQueryFilter(ModeloExtensions.FiltroEmpresa, l => l.EmpresaId != Guid.Empty);
            if (tipo == "simples")
            {
                linha.HasOne(l => l.Factura).WithMany().HasForeignKey(l => l.FacturaId)
                    .HasPrincipalKey(f => f.Id).HasConstraintName("FK_Linha_Factura");
            }
            else
            {
                m.Entity<Factura>().HasAlternateKey(["EmpresaId", "Id"]).HasName("AK_Factura_Empresa");
                linha.HasOne(l => l.Factura).WithMany().HasForeignKey("FacturaId", "EmpresaId")
                    .HasPrincipalKey("EmpresaId", "Id").HasConstraintName("FK_Linha_Factura");
                linha.HasIndex(["FacturaId", "EmpresaId"], "IX_Linha_Factura");
            }
        });

        Assert.Contains("FK_Linha_Factura", Assert.Single(violacoes));
    }

    [Fact]
    public void Verificar_ChaveEstrangeiraEntreEmpresasSemEmpresaIdComTabelaLonga_ViolacaoDaTabelaEDaChave()
    {
        var tabela = new string('x', 31);

        var violacoes = Verificar(m =>
        {
            m.Entity<Factura>().HasQueryFilter(ModeloExtensions.FiltroEmpresa, f => f.EmpresaId != Guid.Empty);
            m.Entity<Linha>().ToTable(tabela).HasQueryFilter(ModeloExtensions.FiltroEmpresa, l => l.EmpresaId != Guid.Empty)
                .HasOne(l => l.Factura).WithMany().HasForeignKey(l => l.FacturaId)
                .HasPrincipalKey(f => f.Id).HasConstraintName("FK_Linha_Factura");
        });

        Assert.Equal(2, violacoes.Count);
        Assert.Contains(violacoes, v => v.Contains(tabela, StringComparison.Ordinal));
        Assert.Contains(violacoes, v => v.Contains("FK_Linha_Factura", StringComparison.Ordinal));
    }

    [Fact]
    public void Verificar_SetNullComEmpresaId_UmaViolacao()
    {
        var violacoes = Verificar(m =>
        {
            m.Entity<Factura>().HasQueryFilter(ModeloExtensions.FiltroEmpresa, f => f.EmpresaId != Guid.Empty);
            m.Entity<Factura>().HasAlternateKey(["EmpresaId", "Id"]).HasName("AK_Factura_Empresa");
            var linha = m.Entity<Linha>();
            linha.Ignore(l => l.Factura);
            linha.HasQueryFilter(ModeloExtensions.FiltroEmpresa, l => l.EmpresaId != Guid.Empty);
            linha.HasOne<Factura>().WithMany().HasForeignKey("EmpresaId", "FacturaOrigemId")
                .HasPrincipalKey("EmpresaId", "Id").OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_Linha_FacturaOrigem");
            linha.HasIndex(["EmpresaId", "FacturaOrigemId"], "IX_Linha_FacturaOrigem");
        });

        Assert.Contains("FK_Linha_FacturaOrigem", Assert.Single(violacoes));
    }

    [Theory]
    [InlineData("tabela")]
    [InlineData("coluna")]
    [InlineData("chave primária")]
    [InlineData("índice")]
    [InlineData("chave estrangeira")]
    [InlineData("chave alternativa")]
    public void Verificar_IdentificadorCom31Caracteres_UmaViolacao(string tipo)
    {
        var nome = new string('x', 31);

        var violacoes = Verificar(m =>
        {
            ClienteConforme(m, c =>
            {
                switch (tipo)
                {
                    case "tabela":
                        c.ToTable(nome);
                        break;
                    case "coluna":
                        c.Property(x => x.Contagem).HasColumnName(nome);
                        break;
                    case "chave primária":
                        c.HasKey(x => x.Id).HasName(nome);
                        break;
                    case "índice":
                        c.HasIndex(x => x.Nome).HasDatabaseName(nome);
                        break;
                    case "chave alternativa":
                        c.HasAlternateKey(x => x.Contagem).HasName(nome);
                        break;
                    default:
                        m.Entity<Pedido>().HasOne(p => p.Cliente).WithMany()
                            .HasForeignKey(p => p.ClienteId).HasConstraintName(nome);
                        break;
                }
            });
        });

        var violacao = Assert.Single(violacoes);
        Assert.Contains(nome, violacao);
    }

    [Theory]
    [InlineData("decimal")]
    [InlineData("decimal?")]
    [InlineData("conversor")]
    public void Verificar_DecimalSemPrecisao_UmaViolacao(string tipo)
    {
        var violacoes = Verificar(m =>
        {
            if (tipo == "decimal")
            {
                m.Entity<Cliente>().Property(x => x.Nome).HasMaxLength(50);
                m.Entity<Cliente>().Property(x => x.Notas).TextoLivre();
            }
            else if (tipo == "conversor")
            {
                m.Entity<ComPreco>().Property(x => x.Preco)
                    .HasConversion(new ValueConverter<Preco, decimal>(p => p.Valor, v => new Preco(v)));
            }
            else
            {
                m.Entity<ComDecimalNulo>();
            }
        });

        var esperado = tipo switch
        {
            "decimal" => nameof(Cliente.Saldo),
            "conversor" => nameof(ComPreco.Preco),
            _ => nameof(ComDecimalNulo.Valor),
        };
        Assert.Contains(esperado, Assert.Single(violacoes));
    }

    [Theory]
    [InlineData("string")]
    [InlineData("enum")]
    [InlineData("conversor")]
    [InlineData("tipo complexo")]
    public void Verificar_StringSemTamanho_UmaViolacao(string tipo)
    {
        var violacoes = Verificar(m =>
        {
            if (tipo == "string")
            {
                m.Entity<Cliente>().Property(x => x.Nome).HasMaxLength(50);
                m.Entity<Cliente>().Property(x => x.Saldo).HasPrecision(18, 2);
            }
            else if (tipo == "tipo complexo")
            {
                m.Entity<ComMorada>().ComplexProperty(x => x.Morada);
            }
            else if (tipo == "conversor")
            {
                m.Entity<ComEstado>().Property(x => x.Estado).HasConversion(new EnumToStringConverter<Estado>());
            }
            else
            {
                m.Entity<ComEstado>().Property(x => x.Estado).HasConversion<string>();
            }
        });

        var esperado = tipo switch
        {
            "string" => nameof(Cliente.Notas),
            "tipo complexo" => nameof(Morada.Rua),
            _ => nameof(ComEstado.Estado),
        };
        Assert.Contains(esperado, Assert.Single(violacoes));
    }

    [Theory]
    [InlineData("índice")]
    [InlineData("chave alternativa")]
    public void Verificar_TextoLivreEmChaveOuIndice_UmaViolacao(string tipo)
    {
        var violacoes = Verificar(m =>
        {
            ClienteConforme(m, c =>
            {
                if (tipo == "índice")
                {
                    c.HasIndex(x => x.Notas);
                }
                else
                {
                    c.HasAlternateKey(x => x.Notas);
                }
            });
        });

        Assert.Contains(nameof(Cliente.Notas), Assert.Single(violacoes));
    }

    [Fact]
    public void Verificar_EntidadeDeEmpresaSemFiltro_UmaViolacao()
    {
        var violacoes = Verificar(m =>
        {
            ClienteConforme(m);
            m.Entity<Factura>();
        });

        Assert.Contains(nameof(Factura), Assert.Single(violacoes));
    }

    [Theory]
    [InlineData("HasColumnType", nameof(Cliente.Nome))]
    [InlineData("HasDefaultValueSql", nameof(Cliente.Contagem))]
    [InlineData("HasComputedColumnSql", nameof(Cliente.Contagem))]
    [InlineData("IsRowVersion", nameof(Cliente.Carimbo))]
    public void Verificar_ConstrucaoDeSgbd_UmaViolacao(string construcao, string propriedade)
    {
        var violacoes = Verificar(m =>
        {
            ClienteConforme(m, c =>
            {
                switch (construcao)
                {
                    case "HasColumnType":
                        c.Property(x => x.Nome).HasColumnType("nvarchar(50)");
                        break;
                    case "HasDefaultValueSql":
                        c.Property(x => x.Contagem).HasDefaultValueSql("0");
                        break;
                    case "HasComputedColumnSql":
                        c.Property(x => x.Contagem).HasComputedColumnSql("1");
                        break;
                    default:
                        c.Property(x => x.Carimbo).IsRowVersion();
                        break;
                }
            });
        });

        Assert.Contains(propriedade, Assert.Single(violacoes));
    }
}
