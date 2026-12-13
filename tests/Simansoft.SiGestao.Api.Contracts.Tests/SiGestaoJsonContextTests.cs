using System.Text.Json;

using Simansoft.SiGestao.Api.Contracts;

namespace Simansoft.SiGestao.Api.Contracts.Tests;

public class SiGestaoJsonContextTests
{
    [Fact]
    public void IdaEVolta_PedidoEntrar_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoEntrar("ana@exemplo.test", "palavra-passe-de-teste");

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoEntrar);
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoEntrar);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal("ana@exemplo.test", documento.RootElement.GetProperty("email").GetString());
        Assert.Equal("palavra-passe-de-teste", documento.RootElement.GetProperty("palavraPasse").GetString());
        Assert.Equal(pedido, lido);
    }

    [Fact]
    public void IdaEVolta_PedidoRenovar_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoRenovar("token-de-renovacao-de-teste");

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoRenovar);
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoRenovar);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal("token-de-renovacao-de-teste", documento.RootElement.GetProperty("tokenRenovacao").GetString());
        Assert.Equal(pedido, lido);
    }
}
