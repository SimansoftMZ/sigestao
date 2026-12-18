using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.SampleData.Cenarios;

/// <summary>Três empresas fixas e vinte geradas com a semente 42.</summary>
public sealed class Demonstracao : Cenario
{
    private static readonly string[] _nuitFixas = ["400000001", "400000002", "400000003"];

    // Lista (e não conjunto) para manter a ordem de geração, de que dependem os nomes dos utilizadores.
    private static readonly List<string> _nuitGeradas = [.. GerarEmpresas().Select(e => e.NumeroFiscal)];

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

    /// <summary>Vinte e oito utilizadores: o administrador da instalação, dois por empresa fixa, um contabilista e um administrador por empresa gerada.</summary>
    public override IReadOnlyList<UtilizadorFicticio> CriarUtilizadores()
    {
        var nomes = new GeradorDadosFicticios(42);
        var utilizadores = new List<UtilizadorFicticio> { new(nomes.GerarNomePessoa(), "admin@exemplo.test", AdministradorInstalacao: true) };
        foreach (var nuit in _nuitFixas)
        {
            utilizadores.Add(new(nomes.GerarNomePessoa(), $"admin.{nuit}@exemplo.test"));
            utilizadores.Add(new(nomes.GerarNomePessoa(), $"operador.{nuit}@exemplo.test"));
        }

        utilizadores.Add(new(nomes.GerarNomePessoa(), "contabilista@exemplo.test"));
        utilizadores.AddRange(_nuitGeradas.Select(nuit => new UtilizadorFicticio(nomes.GerarNomePessoa(), $"admin.{nuit}@exemplo.test")));
        return utilizadores;
    }

    /// <summary>Perfis «IT» e «Consulta» nas empresas fixas; nas outras, nenhum.</summary>
    /// <param name="empresa">Empresa a que se dão os perfis.</param>
    public override IReadOnlyList<PerfilFicticio> CriarPerfis(Empresa empresa)
    {
        ArgumentNullException.ThrowIfNull(empresa);
        return Fixa(empresa)
            ? [new PerfilFicticio("IT", ["Acessos.Gerir", "Utilizadores.RedefinirPalavraPasse"]), new PerfilFicticio("Consulta", [])]
            : [];
    }

    /// <summary>Acessos das empresas fixas e das geradas; qualquer outra empresa não recebe nenhum.</summary>
    /// <param name="empresa">Empresa a que se dão os acessos.</param>
    public override IReadOnlyList<AcessoFicticio> CriarAcessos(Empresa empresa)
    {
        ArgumentNullException.ThrowIfNull(empresa);
        if (Fixa(empresa))
        {
            return
            [
                new AcessoFicticio($"admin.{empresa.NumeroFiscal}@exemplo.test", "Administrador"),
                new AcessoFicticio($"operador.{empresa.NumeroFiscal}@exemplo.test", "Consulta"),
                new AcessoFicticio("contabilista@exemplo.test", "Consulta"),
            ];
        }

        return empresa.Pais == "MZ" && _nuitGeradas.Contains(empresa.NumeroFiscal)
            ? [new AcessoFicticio($"admin.{empresa.NumeroFiscal}@exemplo.test", "Administrador")]
            : [];
    }

    /// <summary>Um convite «Consulta» para <c>convidado@exemplo.test</c> na primeira empresa fixa; nas outras, nenhum.</summary>
    /// <param name="empresa">Empresa a que se dão os convites.</param>
    public override IReadOnlyList<ConviteFicticio> CriarConvites(Empresa empresa)
    {
        ArgumentNullException.ThrowIfNull(empresa);
        return (empresa.Pais, empresa.NumeroFiscal) == ("MZ", "400000001") ? [new ConviteFicticio("convidado@exemplo.test", "Consulta")] : [];
    }

    private static bool Fixa(Empresa empresa) => empresa.Pais == "MZ" && _nuitFixas.Contains(empresa.NumeroFiscal);

    private static List<Empresa> GerarEmpresas()
    {
        var gerador = new GeradorDadosFicticios(42);
        return [.. Enumerable.Range(0, 20).Select(_ => gerador.GerarEmpresa())];
    }
}
