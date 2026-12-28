using System.Net;
using System.Text;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Core.Tests.Auditoria;

/// <summary>Contexto com entidades de prova para o escritor de <c>Dados</c>. Não liga a nenhuma base.</summary>
public sealed class ContextoProva(DbContextOptions<ContextoProva> opcoes, EmpresaActual empresaActual, ContextoAuditoria contextoAuditoria)
    : SiGestaoDbContext(opcoes, empresaActual, contextoAuditoria)
{
    public static ContextoProva Criar(string sgbd, params IInterceptor[] interceptores)
    {
        var opcoes = new DbContextOptionsBuilder<ContextoProva>();
        if (sgbd == ContentoresSgbd.PostgreSql)
        {
            opcoes.UseNpgsql("Host=localhost;Database=sem_ligacao;Username=x;Password=x");
        }
        else
        {
            opcoes.UseSqlServer("Server=localhost;Database=sem_ligacao;User Id=x;Password=x");
        }

        opcoes.AddInterceptors(interceptores);

        var empresa = new EmpresaActual();
        empresa.Definir(Guid.CreateVersion7());
        return new ContextoProva(opcoes.Options, empresa, new ContextoAuditoria(TimeProvider.System));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        var tipos = modelBuilder.EntidadeDeEmpresa<EntidadeTipos>(this);
        tipos.Property<string>("Sombra");
        tipos.ComplexProperty(e => e.Morada, m => m.ComplexProperty(x => x.Interior));

        modelBuilder.EntidadeDeEmpresa<EntidadeSimples>(this);

        var segredos = modelBuilder.EntidadeDeEmpresa<EntidadeSegredos>(this);
        segredos.Property(e => e.Palavra).OcultoNaAuditoria();
        segredos.Property(e => e.Cache).ForaDaAuditoria();
        segredos.Property(e => e.BytesParaTexto).HasConversion(
            new ValueConverter<byte[], string>(v => Convert.ToHexString(v), v => Convert.FromHexString(v)));
        segredos.Property(e => e.TextoParaBytes).HasConversion(
            new ValueConverter<string, byte[]>(v => Encoding.UTF8.GetBytes(v), v => Encoding.UTF8.GetString(v)));
        segredos.ComplexProperty(e => e.Morada, m =>
        {
            m.Property(x => x.Segredo).OcultoNaAuditoria();
            m.Property(x => x.Cache).ForaDaAuditoria();
            m.ComplexProperty(x => x.Interior);
        });

        // Os tipos que o escritor recusa.
        var desconhecido = modelBuilder.EntidadeDeEmpresa<EntidadeDesconhecida>(this);
        if (Database.IsNpgsql())
        {
            desconhecido.Property(e => e.Endereco);
            desconhecido.Ignore(e => e.Variante);
        }
        else
        {
            // O SQL Server converte o IPAddress em texto; o sql_variant fica como object.
            desconhecido.Ignore(e => e.Endereco);
            desconhecido.Property(e => e.Variante).HasColumnType("sql_variant");
        }

        modelBuilder.EntidadeDeEmpresa<EntidadeColeccao>(this);
        modelBuilder.EntidadeDeEmpresa<EntidadeColeccaoComplexa>(this)
            .ComplexCollection(e => e.Itens, i => i.ToJson());
        modelBuilder.EntidadeDeEmpresa<EntidadeOpcional>(this).ComplexProperty(e => e.Extra);

        // Valores que a base pode gerar.
        modelBuilder.EntidadeDeEmpresa<EntidadeGerada>(this).Property(e => e.Numero).ValueGeneratedOnAdd();
        modelBuilder.EntidadeDeEmpresa<EntidadeValorPorOmissao>(this).Property(e => e.Numero).HasDefaultValue(7);
        var marcada = modelBuilder.EntidadeDeEmpresa<EntidadeGeradaMarcada>(this);
        marcada.Property(e => e.Fora).ValueGeneratedOnAdd().ForaDaAuditoria();
        marcada.Property(e => e.Oculto).HasDefaultValue(7).OcultoNaAuditoria();

        // Escritas em lote: fora da auditoria, derivado de base marcada e tipo partilhado.
        modelBuilder.EntidadeDeEmpresa<EntidadeFora>(this)
            .ForaDaAuditoria()
            .ReferenciaDeEmpresa(e => e.SimplesId, DeleteBehavior.ClientSetNull, e => e.Simples);
        modelBuilder.EntidadeDeEmpresa<BaseFora>(this).ForaDaAuditoria();
        modelBuilder.Entity<DerivadoDeFora>();
        modelBuilder.SharedTypeEntity<EntidadePartilhada>(EntidadePartilhada.Auditada, e => e.ToTable(EntidadePartilhada.Auditada));
        modelBuilder.SharedTypeEntity<EntidadePartilhada>(EntidadePartilhada.Fora, e =>
        {
            e.ToTable(EntidadePartilhada.Fora);
            e.ForaDaAuditoria();
        });
    }
}

public enum CorProva
{
    Azul = 1,
    Verde = 2,
}

public class InteriorProva
{
    public string Nota { get; set; } = "nota";

    public int Numero { get; set; } = 3;
}

public class MoradaProva
{
    public string Rua { get; set; } = "Rua A";

    public string Segredo { get; set; } = "segredo";

    public string Cache { get; set; } = "cache";

    public InteriorProva Interior { get; set; } = new();
}

public class EntidadeTipos : EntidadeDeEmpresa
{
    public string Texto { get; set; } = "texto";

    public char Letra { get; set; } = 'x';

    public bool Sim { get; set; } = true;

    public byte Octeto { get; set; } = 200;

    public short Curto { get; set; } = -300;

    public int Inteiro { get; set; } = 70_000;

    public long Longo { get; set; } = 5_000_000_000;

    public float Simples { get; set; } = 1.5f;

    public double Duplo { get; set; } = 2.25;

    public decimal Preco { get; set; } = 1234.56m;

    public Guid Referencia { get; set; } = new("01890a5d-ac96-774b-bcce-b302099a8057");

    public DateTime Momento { get; set; } = new DateTime(2026, 3, 1, 10, 20, 30, DateTimeKind.Utc).AddTicks(1_234_567);

    public DateTimeOffset Instante { get; set; } = new(2026, 3, 2, 11, 22, 33, TimeSpan.Zero);

    public DateOnly Dia { get; set; } = new(2026, 3, 3);

    public TimeOnly Hora { get; set; } = new(13, 14, 15);

    public TimeSpan Duracao { get; set; } = new(1, 2, 3);

    public CorProva Cor { get; set; } = CorProva.Verde;

    public string? Nulo { get; set; }

    public int? NumeroNulo { get; set; }

    public MoradaProva Morada { get; set; } = new();
}

/// <summary>Interface comum a uma entidade auditada e a uma fora.</summary>
public interface IComNome
{
    string Nome { get; }
}

/// <summary>Interface só de entidades fora da auditoria.</summary>
public interface ISoFora
{
    string Descricao { get; }
}

public class EntidadeSimples : EntidadeDeEmpresa, IComNome
{
    public string Nome { get; set; } = "A";

    public int Numero { get; set; } = 1;
}

public class EntidadeSegredos : EntidadeDeEmpresa
{
    public string Nome { get; set; } = "A";

    public string? Palavra { get; set; }

    public string Cache { get; set; } = "cache";

    public byte[]? Bytes { get; set; }

    public byte[] BytesParaTexto { get; set; } = [1, 2];

    public string TextoParaBytes { get; set; } = "claro";

    public MoradaProva Morada { get; set; } = new();
}

public class EntidadeDesconhecida : EntidadeDeEmpresa
{
    public IPAddress Endereco { get; set; } = IPAddress.Loopback;

    public object Variante { get; set; } = new Version(1, 0);
}

public class EntidadeColeccao : EntidadeDeEmpresa
{
    public List<int> Numeros { get; set; } = [1, 2];
}

public class EntidadeColeccaoComplexa : EntidadeDeEmpresa
{
    public List<InteriorProva> Itens { get; set; } = [new()];
}

public class EntidadeOpcional : EntidadeDeEmpresa
{
    public InteriorProva? Extra { get; set; }
}

public class EntidadeGerada : EntidadeDeEmpresa
{
    public int Numero { get; set; }
}

public class EntidadeValorPorOmissao : EntidadeDeEmpresa
{
    public int Numero { get; set; }
}

public class EntidadeGeradaMarcada : EntidadeDeEmpresa
{
    public string Nome { get; set; } = "A";

    public int Fora { get; set; }

    public int Oculto { get; set; }
}

public class EntidadeFora : EntidadeDeEmpresa, IComNome, ISoFora
{
    public string Nome { get; set; } = "A";

    public string Descricao { get; set; } = "fora";

    public Guid? SimplesId { get; set; }

    public EntidadeSimples? Simples { get; set; }
}

public class BaseFora : EntidadeDeEmpresa, ISoFora
{
    public string Descricao { get; set; } = "fora";
}

public class DerivadoDeFora : BaseFora;

public class EntidadePartilhada : Entidade
{
    public const string Auditada = "PartilhadaAuditada";

    public const string Fora = "PartilhadaFora";

    public string Nome { get; set; } = "A";
}
