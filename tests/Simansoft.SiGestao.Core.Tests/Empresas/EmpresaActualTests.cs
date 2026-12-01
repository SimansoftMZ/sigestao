using Simansoft.SiGestao.Core.Empresas;

namespace Simansoft.SiGestao.Core.Tests.Empresas;

public class EmpresaActualTests
{
    [Fact]
    public void Id_SemDefinir_ENulo()
    {
        Assert.Null(new EmpresaActual().Id);
    }

    [Fact]
    public void Definir_PrimeiraVez_GuardaId()
    {
        var a = Guid.CreateVersion7();
        var actual = new EmpresaActual();

        actual.Definir(a);

        Assert.Equal(a, actual.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Definir_SegundaVez_LancaInvalidOperationException(bool mesmoId)
    {
        var a = Guid.CreateVersion7();
        var b = mesmoId ? a : Guid.CreateVersion7();
        var actual = new EmpresaActual();
        actual.Definir(a);

        Assert.Throws<InvalidOperationException>(() => actual.Definir(b));

        Assert.Equal(a, actual.Id);
    }

    [Fact]
    public void Definir_GuidVazio_LancaArgumentException()
    {
        var actual = new EmpresaActual();

        Assert.ThrowsAny<ArgumentException>(() => actual.Definir(Guid.Empty));

        Assert.Null(actual.Id);
    }
}
