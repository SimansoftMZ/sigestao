using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.SampleData;

/// <summary>Gera empresas fictícias de forma determinista a partir de uma semente.</summary>
public sealed class GeradorDadosFicticios
{
    private static readonly string[] _apelidos =
        ["Machava", "Sitoe", "Mondlane", "Cossa", "Tembe", "Chissano", "Macuacua", "Nhaca", "Muianga", "Bila"];

    private static readonly string[] _nomesProprios =
        ["Ana", "Carlos", "Fátima", "Joaquim", "Lurdes", "Manuel", "Rita", "Samora", "Telma", "Zacarias"];

    private static readonly string[] _lugares =
        ["Maputo", "Matola", "Beira", "Nampula", "Quelimane", "Tete", "Xai-Xai", "Inhambane", "Pemba", "Lichinga"];

    private static readonly string[] _formas = ["Lda", "SA", "& Filhos"];

    private readonly Random _aleatorio;
    private readonly HashSet<string> _nuitUsados = [];

    /// <summary>Cria um gerador; a mesma semente dá sempre a mesma sequência.</summary>
    public GeradorDadosFicticios(int semente) => _aleatorio = new Random(semente);

    /// <summary>Gera o nome de pessoa seguinte (nome próprio e apelido).</summary>
    public string GerarNomePessoa() => $"{_nomesProprios[_aleatorio.Next(_nomesProprios.Length)]} {_apelidos[_aleatorio.Next(_apelidos.Length)]}";

    /// <summary>Gera a empresa seguinte (país MZ, NUIT único neste gerador).</summary>
    public Empresa GerarEmpresa()
    {
        string nuit;
        do
        {
            nuit = _aleatorio.Next(100_000_000, 1_000_000_000).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        while (!_nuitUsados.Add(nuit));

        var apelido = _apelidos[_aleatorio.Next(_apelidos.Length)];
        var lugar = _lugares[_aleatorio.Next(_lugares.Length)];
        var forma = _formas[_aleatorio.Next(_formas.Length)];
        var nome = forma == "& Filhos" ? $"{apelido} & Filhos" : $"{apelido} de {lugar}, {forma}";
        return new Empresa(nome, "MZ", nuit, "Africa/Maputo");
    }
}
