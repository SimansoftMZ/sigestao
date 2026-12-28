using System.Reflection;

using Simansoft.SiGestao.Core.Tests.Dados;

using Xunit.v3;

[assembly: ApagarBases]

namespace Simansoft.SiGestao.Core.Tests.Dados;

/// <summary>Apaga, no fim de cada teste, as bases que ele criou.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class ApagarBasesAttribute : BeforeAfterTestAttribute
{
    /// <summary>Regista uma base do teste actual.</summary>
    public static void Registar(BaseTeste bd)
    {
    }

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
    }
}
