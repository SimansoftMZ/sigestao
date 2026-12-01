using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Tests.Dados;

public class UtcConverterTests
{
    [Fact]
    public void ConvertToProvider_Utc_DevolveOMesmoValor()
    {
        var valor = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

        var resultado = (DateTime)new UtcConverter().ConvertToProvider(valor)!;

        Assert.Equal(valor, resultado);
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void ConvertToProvider_NaoUtc_LancaArgumentException(DateTimeKind kind)
    {
        var valor = new DateTime(2026, 12, 1, 10, 0, 0, kind);

        Assert.ThrowsAny<ArgumentException>(() => new UtcConverter().ConvertToProvider(valor));
    }

    [Fact]
    public void ConvertFromProvider_Unspecified_DevolveKindUtc()
    {
        var valor = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Unspecified);

        var resultado = (DateTime)new UtcConverter().ConvertFromProvider(valor)!;

        Assert.Equal(valor.Ticks, resultado.Ticks);
        Assert.Equal(DateTimeKind.Utc, resultado.Kind);
    }
}
