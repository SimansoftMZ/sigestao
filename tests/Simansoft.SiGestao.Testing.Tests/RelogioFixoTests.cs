namespace Simansoft.SiGestao.Testing.Tests;

public class RelogioFixoTests
{
    [Fact]
    public void GetUtcNow_HoraComDesvio_DevolveMesmoInstanteEmUtc()
    {
        var dado = new DateTimeOffset(2027, 1, 1, 0, 30, 0, TimeSpan.FromHours(2));

        var utc = new RelogioFixo(dado).GetUtcNow();

        Assert.Equal(dado, utc);
        Assert.Equal(TimeSpan.Zero, utc.Offset);
    }
}
