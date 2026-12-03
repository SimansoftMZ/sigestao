using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Numeracao;

/// <summary>Série de numeração de um tipo de documento.</summary>
public sealed class Serie : EntidadeDeEmpresa
{
    /// <summary>Cria uma série, com a continuação do software anterior se indicada.</summary>
    /// <param name="tipoDocumento">Tipo do documento: 1 a 5 letras maiúsculas.</param>
    /// <param name="codigo">Código da série: 1 a 10 letras maiúsculas ou algarismos.</param>
    /// <param name="ultimoNumero">Último número do software anterior, pelo menos 1; indica-se com <paramref name="ultimaData"/>.</param>
    /// <param name="ultimaData">Data do último documento do software anterior; indica-se com <paramref name="ultimoNumero"/>.</param>
    /// <exception cref="ArgumentException">Algum valor é inválido.</exception>
    public Serie(string tipoDocumento, string codigo, int? ultimoNumero = null, DateOnly? ultimaData = null)
    {
        if (!Valido(tipoDocumento, 5, apenasLetras: true))
        {
            throw new ArgumentException("O tipo de documento deve ter de 1 a 5 letras maiúsculas (A–Z).", nameof(tipoDocumento));
        }

        if (!Valido(codigo, 10, apenasLetras: false))
        {
            throw new ArgumentException("O código da série deve ter de 1 a 10 letras maiúsculas (A–Z) ou algarismos.", nameof(codigo));
        }

        if (ultimoNumero is < 1)
        {
            throw new ArgumentException("O último número do software anterior deve ser pelo menos 1.", nameof(ultimoNumero));
        }

        if (ultimoNumero is null != ultimaData is null)
        {
            throw new ArgumentException(
                "O último número e a última data do software anterior indicam-se juntos.",
                ultimoNumero is null ? nameof(ultimoNumero) : nameof(ultimaData));
        }

        TipoDocumento = tipoDocumento;
        Codigo = codigo;
        if (ultimoNumero is { } numero && ultimaData is { } data)
        {
            Contadores.Add(new ContadorSerie(Id, data.Year, numero, data));
        }
    }

    // Usado pelo EF Core para materializar sem validar.
    private Serie()
    {
        TipoDocumento = string.Empty;
        Codigo = string.Empty;
    }

    /// <summary>Tipo do documento (1 a 5 letras maiúsculas).</summary>
    public string TipoDocumento { get; private set; }

    /// <summary>Código da série (1 a 10 letras maiúsculas ou algarismos).</summary>
    public string Codigo { get; private set; }

    internal List<ContadorSerie> Contadores { get; } = [];

    private static bool Valido(string? texto, int maximo, bool apenasLetras)
    {
        if (texto is null || texto.Length is 0 || texto.Length > maximo)
        {
            return false;
        }

        foreach (var c in texto)
        {
            if (c is not (>= 'A' and <= 'Z') && (apenasLetras || c is not (>= '0' and <= '9')))
            {
                return false;
            }
        }

        return true;
    }
}
