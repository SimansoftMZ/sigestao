using System.Globalization;

namespace Simansoft.SiGestao.Core.Numeracao;

/// <summary>Número de um documento: tipo, código da série, ano e sequência.</summary>
/// <param name="TipoDocumento">Tipo do documento.</param>
/// <param name="Codigo">Código da série.</param>
/// <param name="Ano">Ano da numeração.</param>
/// <param name="Numero">Número sequencial dentro do ano.</param>
public readonly record struct NumeroDocumento(string TipoDocumento, string Codigo, int Ano, int Numero)
{
    /// <summary>Escreve o número no formato <c>FT A2026/15</c>, sem zeros à esquerda e independente da cultura.</summary>
    /// <returns>O texto do número.</returns>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{TipoDocumento} {Codigo}{Ano}/{Numero}");
}
