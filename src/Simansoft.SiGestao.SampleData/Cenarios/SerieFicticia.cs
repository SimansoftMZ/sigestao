namespace Simansoft.SiGestao.SampleData.Cenarios;

/// <summary>Série fictícia de uma empresa, com a continuação opcional do último número e da última data.</summary>
/// <param name="TipoDocumento">Tipo de documento (por exemplo, <c>FT</c>).</param>
/// <param name="Codigo">Código da série (por exemplo, <c>A</c>).</param>
/// <param name="UltimoNumero">Último número já emitido, se a série continua uma numeração anterior.</param>
/// <param name="UltimaData">Data do último documento emitido, se a série continua uma numeração anterior.</param>
public sealed record SerieFicticia(string TipoDocumento, string Codigo, int? UltimoNumero = null, DateOnly? UltimaData = null);
