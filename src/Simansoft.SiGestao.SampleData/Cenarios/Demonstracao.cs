using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.SampleData.Cenarios;

/// <summary>Três empresas fixas e vinte geradas com a semente 42.</summary>
public sealed class Demonstracao : Cenario
{
    private static readonly HashSet<string> _nuitGeradas = [.. GerarEmpresas().Select(e => e.NumeroFiscal)];

    /// <inheritdoc/>
    public override string Nome => "Demonstracao";

    /// <inheritdoc/>
    public override IReadOnlyList<Empresa> CriarEmpresas() =>
    [
        new Empresa("Ferragens da Matola, Lda", "MZ", "400000001", "Africa/Maputo"),
        new Empresa("Transportes da Beira, SA", "MZ", "400000002", "Africa/Maputo"),
        new Empresa("Machava & Filhos", "MZ", "400000003", "Africa/Maputo"),
        .. GerarEmpresas(),
    ];

    /// <summary>
    /// Séries das empresas deste cenário, reconhecidas pelo país e pelo NUIT; qualquer outra empresa não recebe nenhuma.
    /// </summary>
    /// <param name="empresa">Empresa a que se dão as séries.</param>
    public override IReadOnlyList<SerieFicticia> CriarSeries(Empresa empresa)
    {
        ArgumentNullException.ThrowIfNull(empresa);
        return (empresa.Pais, empresa.NumeroFiscal) switch
        {
            ("MZ", "400000001") => [new SerieFicticia("FT", "A", 1234, new DateOnly(2026, 6, 30)), new SerieFicticia("NC", "A")],
            ("MZ", "400000002" or "400000003") => [new SerieFicticia("FT", "A"), new SerieFicticia("NC", "A")],
            ("MZ", var nuit) when _nuitGeradas.Contains(nuit) => [new SerieFicticia("FT", "A")],
            _ => [],
        };
    }

    private static List<Empresa> GerarEmpresas()
    {
        var gerador = new GeradorDadosFicticios(42);
        return [.. Enumerable.Range(0, 20).Select(_ => gerador.GerarEmpresa())];
    }
}
