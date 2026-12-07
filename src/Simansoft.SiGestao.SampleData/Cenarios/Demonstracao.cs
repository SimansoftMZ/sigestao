using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.SampleData.Cenarios;

/// <summary>Três empresas fixas e vinte geradas com a semente 42.</summary>
public sealed class Demonstracao : Cenario
{
    /// <inheritdoc/>
    public override string Nome => "Demonstracao";

    /// <inheritdoc/>
    public override IReadOnlyList<Empresa> CriarEmpresas()
    {
        var gerador = new GeradorDadosFicticios(42);
        return
        [
            new Empresa("Ferragens da Matola, Lda", "MZ", "400000001", "Africa/Maputo"),
            new Empresa("Transportes da Beira, SA", "MZ", "400000002", "Africa/Maputo"),
            new Empresa("Machava & Filhos", "MZ", "400000003", "Africa/Maputo"),
            .. Enumerable.Range(0, 20).Select(_ => gerador.GerarEmpresa()),
        ];
    }

    /// <inheritdoc/>
    public override IReadOnlyList<SerieFicticia> CriarSeries(Empresa empresa)
    {
        ArgumentNullException.ThrowIfNull(empresa);
        return empresa.NumeroFiscal switch
        {
            "400000001" => [new SerieFicticia("FT", "A", 1234, new DateOnly(2026, 6, 30)), new SerieFicticia("NC", "A")],
            "400000002" or "400000003" => [new SerieFicticia("FT", "A"), new SerieFicticia("NC", "A")],
            _ => [new SerieFicticia("FT", "A")],
        };
    }
}
