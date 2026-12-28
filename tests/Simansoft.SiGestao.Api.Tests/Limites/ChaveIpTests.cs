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

    // Sem zona cabe nos 45 caracteres da coluna; com ela podia passar.
    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("2001:db8:1:2:aaaa::1", "2001:db8:1:2:aaaa::1")]
    [InlineData("fe80::1%12", "fe80::1")]
    [InlineData("fe80:1111:2222:3333:4444:5555:6666:7777%4294967295", "fe80:1111:2222:3333:4444:5555:6666:7777")]
    [InlineData(null, null)]
    public void Texto_Endereco_DevolveEnderecoCompleto(string? endereco, string? esperado)
    {
        var texto = ChaveIp.Texto(endereco is null ? null : IPAddress.Parse(endereco));

        Assert.Equal(esperado, texto);
        Assert.True(texto is null || texto.Length <= 45);
    }
}
