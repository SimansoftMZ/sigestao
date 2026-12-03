using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Numeracao;

/// <summary>Último número atribuído numa série, num ano.</summary>
public sealed class ContadorSerie : EntidadeDeEmpresa
{
    internal ContadorSerie(Guid serieId, int ano, int ultimoNumero, DateOnly ultimaData)
    {
        SerieId = serieId;
        Ano = ano;
        UltimoNumero = ultimoNumero;
        UltimaData = ultimaData;
    }

    // Usado pelo EF Core para materializar sem validar.
    private ContadorSerie()
    {
    }

    /// <summary>Identificador da série.</summary>
    public Guid SerieId { get; private set; }

    /// <summary>Ano do contador.</summary>
    public int Ano { get; private set; }

    /// <summary>Último número atribuído no ano.</summary>
    public int UltimoNumero { get; internal set; }

    /// <summary>Data do último documento numerado.</summary>
    public DateOnly UltimaData { get; internal set; }
}
