using System.Net;

using Simansoft.SiGestao.Api.Limites;

namespace Simansoft.SiGestao.Api.Tests.Limites;

public class ChaveIpTests
{
    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("2001:db8:1:2:aaaa::1", "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:2:bbbb::2", "2001:db8:1:2::/64")]
    public void De_Endereco_DevolveChave(string endereco, string esperada) =>
        Assert.Equal(esperada, ChaveIp.De(IPAddress.Parse(endereco)));

    [Fact]
    public void De_OutroPrefixoIpv6_DevolveOutraChave() =>
        Assert.NotEqual(ChaveIp.De(IPAddress.Parse("2001:db8:1:2::1")), ChaveIp.De(IPAddress.Parse("2001:db8:1:3::1")));

    [Fact]
    public void De_Nulo_DevolveChaveVazia() =>
        Assert.Equal(string.Empty, ChaveIp.De(null));
}
