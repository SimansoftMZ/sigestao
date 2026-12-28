using System.Collections.Concurrent;
using System.Reflection;

using Simansoft.SiGestao.Core.Tests.Dados;

using Xunit.v3;

[assembly: ApagarBases]

namespace Simansoft.SiGestao.Core.Tests.Dados;

/// <summary>Apaga, no fim de cada teste, as bases que ele criou.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class ApagarBasesAttribute : BeforeAfterTestAttribute
{
    private static readonly ConcurrentDictionary<string, ConcurrentBag<BaseTeste>> Bases = new();

    /// <summary>Regista uma base do teste actual.</summary>
    public static void Registar(BaseTeste bd) =>
        Bases.GetOrAdd(TestContext.Current.Test!.UniqueID, _ => []).Add(bd);

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        if (Bases.TryRemove(test.UniqueID, out var bases))
        {
            foreach (var bd in bases)
            {
                bd.Apagar();
            }
        }
    }
}
