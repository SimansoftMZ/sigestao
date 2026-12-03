using Simansoft.SiGestao.Testing.Contentores;

[assembly: AssemblyFixture(typeof(ContentoresSgbd))]

namespace Simansoft.SiGestao.Comunidade.Tests;

/// <summary>Linhas de Theory por SGBD, com o trait <c>Sgbd</c>.</summary>
public static class Sgbds
{
    /// <summary>PostgreSQL e SQL Server.</summary>
    public static IEnumerable<TheoryDataRow<string>> Todos =>
    [
        Linha(ContentoresSgbd.PostgreSql),
        Linha(ContentoresSgbd.SqlServer),
    ];

    private static TheoryDataRow<string> Linha(string sgbd) =>
        new(sgbd) { Traits = new Dictionary<string, HashSet<string>> { ["Sgbd"] = [sgbd] } };
}
