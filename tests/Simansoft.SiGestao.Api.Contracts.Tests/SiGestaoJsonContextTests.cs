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

    [Fact]
    public void IdaEVolta_PedidoMudarPalavraPasse_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoMudarPalavraPasse("palavra-passe-actual", "palavra-passe-nova");

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoMudarPalavraPasse);
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoMudarPalavraPasse);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal("palavra-passe-actual", documento.RootElement.GetProperty("palavraPasseActual").GetString());
        Assert.Equal("palavra-passe-nova", documento.RootElement.GetProperty("palavraPasseNova").GetString());
        Assert.Equal(pedido, lido);
    }

    [Fact]
    public void IdaEVolta_RespostaEu_MantemValoresEmCamelCase()
    {
        var empresa = new RespostaEuEmpresa(Guid.NewGuid(), "Empresa de teste", "Administrador", true);
        var resposta = new RespostaEu(Guid.NewGuid(), "Ana", "ana@exemplo.test", true, false, [empresa]);

        var json = JsonSerializer.Serialize(resposta, SiGestaoJsonContext.Default.RespostaEu);
        var lida = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.RespostaEu)!;

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal(resposta.Id, raiz.GetProperty("id").GetGuid());
        Assert.Equal("Ana", raiz.GetProperty("nome").GetString());
        Assert.Equal("ana@exemplo.test", raiz.GetProperty("email").GetString());
        Assert.True(raiz.GetProperty("administradorInstalacao").GetBoolean());
        Assert.False(raiz.GetProperty("mudarPalavraPasse").GetBoolean());
        var primeira = raiz.GetProperty("empresas")[0];
        Assert.Equal(empresa.Id, primeira.GetProperty("id").GetGuid());
        Assert.Equal("Empresa de teste", primeira.GetProperty("nome").GetString());
        Assert.Equal("Administrador", primeira.GetProperty("perfil").GetString());
        Assert.True(primeira.GetProperty("administrador").GetBoolean());

        // A igualdade do record compara a lista por referência: comparam-se os campos e os elementos.
        Assert.Equal(resposta.Id, lida.Id);
        Assert.Equal(resposta.Nome, lida.Nome);
        Assert.Equal(resposta.Email, lida.Email);
        Assert.Equal(resposta.AdministradorInstalacao, lida.AdministradorInstalacao);
        Assert.Equal(resposta.MudarPalavraPasse, lida.MudarPalavraPasse);
        Assert.Equal(resposta.Empresas.Count, lida.Empresas.Count);
        Assert.Equal(empresa, lida.Empresas[0]);
    }
}
