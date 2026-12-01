using Simansoft.SiGestao.Testing.Contentores;

[assembly: AssemblyFixture(typeof(ContentoresSgbd))]

namespace Simansoft.SiGestao.Core.Tests;

/// <summary>Linhas de Theory por SGBD, com o trait <c>Sgbd</c>.</summary>
public static class Sgbds
{
    /// <summary>PostgreSQL e SQL Server.</summary>
    public static IEnumerable<TheoryDataRow<string>> Todos =>
    [
        Linha(ContentoresSgbd.PostgreSql),
        Linha(ContentoresSgbd.SqlServer),
    ];

    /// <summary>Cada SGBD combinado com cada valor dado.</summary>
    public static IEnumerable<TheoryDataRow<string, T>> Com<T>(params T[] valores) =>
        Todos.SelectMany(t => valores.Select(v => new TheoryDataRow<string, T>(t.Data, v) { Traits = t.Traits }));

    private static TheoryDataRow<string> Linha(string sgbd) =>
        new(sgbd) { Traits = new Dictionary<string, HashSet<string>> { ["Sgbd"] = [sgbd] } };
}
