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
    public void IdaEVolta_PedidoConfirmarEmail_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoConfirmarEmail(Guid.NewGuid(), "token-de-teste");

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoConfirmarEmail);
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoConfirmarEmail);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal(pedido.UtilizadorId, documento.RootElement.GetProperty("utilizadorId").GetGuid());
        Assert.Equal("token-de-teste", documento.RootElement.GetProperty("token").GetString());
        Assert.Equal(pedido, lido);
    }

    [Fact]
    public void IdaEVolta_PedidosRecuperacao_MantemValoresEmCamelCase()
    {
        var recuperar = new PedidoRecuperarPalavraPasse("ana@exemplo.test");
        var concluir = new PedidoConcluirRecuperacao(Guid.NewGuid(), "token-de-teste", "palavra-passe-nova");

        var jsonRecuperar = JsonSerializer.Serialize(recuperar, SiGestaoJsonContext.Default.PedidoRecuperarPalavraPasse);
        var jsonConcluir = JsonSerializer.Serialize(concluir, SiGestaoJsonContext.Default.PedidoConcluirRecuperacao);

        using var documentoRecuperar = JsonDocument.Parse(jsonRecuperar);
        using var documentoConcluir = JsonDocument.Parse(jsonConcluir);
        Assert.Equal("ana@exemplo.test", documentoRecuperar.RootElement.GetProperty("email").GetString());
        Assert.Equal(concluir.UtilizadorId, documentoConcluir.RootElement.GetProperty("utilizadorId").GetGuid());
        Assert.Equal("token-de-teste", documentoConcluir.RootElement.GetProperty("token").GetString());
        Assert.Equal("palavra-passe-nova", documentoConcluir.RootElement.GetProperty("palavraPasse").GetString());
        Assert.Equal(recuperar, JsonSerializer.Deserialize(jsonRecuperar, SiGestaoJsonContext.Default.PedidoRecuperarPalavraPasse));
        Assert.Equal(concluir, JsonSerializer.Deserialize(jsonConcluir, SiGestaoJsonContext.Default.PedidoConcluirRecuperacao));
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
    public void IdaEVolta_PedidoRetirarPalavraPasse_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoRetirarPalavraPasse("palavra-passe-actual");

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoRetirarPalavraPasse);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal("palavra-passe-actual", documento.RootElement.GetProperty("palavraPasseActual").GetString());
        Assert.Equal(pedido, JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoRetirarPalavraPasse));
    }

    [Fact]
    public void IdaEVolta_PedidoMudarPalavraPasse_ActualAusenteLeNulo()
    {
        var lido = JsonSerializer.Deserialize("{\"palavraPasseNova\":\"palavra-passe-nova\"}", SiGestaoJsonContext.Default.PedidoMudarPalavraPasse);

        Assert.NotNull(lido);
        Assert.Null(lido.PalavraPasseActual);
        Assert.Equal("palavra-passe-nova", lido.PalavraPasseNova);
    }

    [Fact]
    public void IdaEVolta_RespostaMetodosEu_MantemValoresEmCamelCase()
    {
        var id = Guid.NewGuid();
        var criada = new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);
        var resposta = new RespostaMetodosEu(
            true,
            [new RespostaChaveAcesso(id, "Telemóvel", criada, null)],
            [new RespostaLoginExterno(id, "Google", "ana@exemplo.test", criada, criada.AddDays(1))]);

        var json = JsonSerializer.Serialize(resposta, SiGestaoJsonContext.Default.RespostaMetodosEu);
        var lida = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.RespostaMetodosEu);

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal(3, raiz.EnumerateObject().Count());
        Assert.True(raiz.GetProperty("palavraPasse").GetBoolean());
        var chave = raiz.GetProperty("chavesAcesso").EnumerateArray().Single();
        Assert.Equal(["id", "nome", "criadaEm", "ultimaUtilizacaoEm"], chave.EnumerateObject().Select(p => p.Name));
        Assert.Equal("Telemóvel", chave.GetProperty("nome").GetString());
        var login = raiz.GetProperty("loginsExternos").EnumerateArray().Single();
        Assert.Equal(["id", "fornecedor", "email", "criadoEm", "ultimaUtilizacaoEm"], login.EnumerateObject().Select(p => p.Name));
        Assert.Equal("Google", login.GetProperty("fornecedor").GetString());
        Assert.NotNull(lida);
        Assert.True(lida.PalavraPasse);
        Assert.Equal(id, Assert.Single(lida.ChavesAcesso).Id);
        Assert.Null(lida.ChavesAcesso[0].UltimaUtilizacaoEm);
        Assert.Equal("ana@exemplo.test", Assert.Single(lida.LoginsExternos).Email);
        Assert.Equal(criada.AddDays(1), lida.LoginsExternos[0].UltimaUtilizacaoEm);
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

    [Fact]
    public void IdaEVolta_PedidoCriarEmpresa_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoCriarEmpresa("Empresa de teste", "MZ", "400000001", "Africa/Maputo", Guid.NewGuid());

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoCriarEmpresa);
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoCriarEmpresa);

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal("Empresa de teste", raiz.GetProperty("nome").GetString());
        Assert.Equal("MZ", raiz.GetProperty("pais").GetString());
        Assert.Equal("400000001", raiz.GetProperty("numeroFiscal").GetString());
        Assert.Equal("Africa/Maputo", raiz.GetProperty("fuso").GetString());
        Assert.Equal(pedido.AdministradorId, raiz.GetProperty("administradorId").GetGuid());
        Assert.Equal(pedido, lido);
    }

    [Fact]
    public void IdaEVolta_RespostaEmpresa_MantemValoresEmCamelCase()
    {
        var resposta = new RespostaEmpresa(Guid.NewGuid(), "Empresa de teste", "MZ", "400000001", "Africa/Maputo", 3);

        var json = JsonSerializer.Serialize(resposta, SiGestaoJsonContext.Default.RespostaEmpresa);
        var lida = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.RespostaEmpresa);

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal(resposta.Id, raiz.GetProperty("id").GetGuid());
        Assert.Equal("Empresa de teste", raiz.GetProperty("nome").GetString());
        Assert.Equal("MZ", raiz.GetProperty("pais").GetString());
        Assert.Equal("400000001", raiz.GetProperty("numeroFiscal").GetString());
        Assert.Equal("Africa/Maputo", raiz.GetProperty("fuso").GetString());
        Assert.Equal(3, raiz.GetProperty("versao").GetInt32());
        Assert.Equal(resposta, lida);
    }

    [Fact]
    public void IdaEVolta_PedidoCriarUtilizador_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoCriarUtilizador("Ana", "ana@exemplo.test", "palavra-passe-temporaria", true);

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoCriarUtilizador);
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoCriarUtilizador);

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal("Ana", raiz.GetProperty("nome").GetString());
        Assert.Equal("ana@exemplo.test", raiz.GetProperty("email").GetString());
        Assert.Equal("palavra-passe-temporaria", raiz.GetProperty("palavraPasse").GetString());
        Assert.True(raiz.GetProperty("administradorInstalacao").GetBoolean());
        Assert.Equal(pedido, lido);
    }

    [Fact]
    public void IdaEVolta_PedidoAlterarUtilizador_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoAlterarUtilizador("Ana Maria", false, true, 4);

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoAlterarUtilizador);
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoAlterarUtilizador);

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal("Ana Maria", raiz.GetProperty("nome").GetString());
        Assert.False(raiz.GetProperty("activo").GetBoolean());
        Assert.True(raiz.GetProperty("administradorInstalacao").GetBoolean());
        Assert.Equal(4, raiz.GetProperty("versao").GetInt32());
        Assert.Equal(pedido, lido);
    }

    [Fact]
    public void IdaEVolta_PedidoRedefinirPalavraPasse_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoRedefinirPalavraPasse("palavra-passe-temporaria");

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoRedefinirPalavraPasse);
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoRedefinirPalavraPasse);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal("palavra-passe-temporaria", documento.RootElement.GetProperty("palavraPasse").GetString());
        Assert.Equal(pedido, lido);
    }

    [Fact]
    public void IdaEVolta_RespostaUtilizador_MantemValoresEmCamelCase()
    {
        var resposta = new RespostaUtilizador(Guid.NewGuid(), "Ana", "ana@exemplo.test", true, false, true, 2);

        var json = JsonSerializer.Serialize(resposta, SiGestaoJsonContext.Default.RespostaUtilizador);
        var lida = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.RespostaUtilizador);

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal(resposta.Id, raiz.GetProperty("id").GetGuid());
        Assert.Equal("Ana", raiz.GetProperty("nome").GetString());
        Assert.Equal("ana@exemplo.test", raiz.GetProperty("email").GetString());
        Assert.True(raiz.GetProperty("activo").GetBoolean());
        Assert.False(raiz.GetProperty("administradorInstalacao").GetBoolean());
        Assert.True(raiz.GetProperty("mudarPalavraPasse").GetBoolean());
        Assert.Equal(2, raiz.GetProperty("versao").GetInt32());
        Assert.Equal(resposta, lida);
    }

    [Fact]
    public void IdaEVolta_ListaDeRespostaEmpresa_MantemElementosEmCamelCase()
    {
        IReadOnlyList<RespostaEmpresa> lista = [new(Guid.NewGuid(), "Alfa", "MZ", "400000001", "Africa/Maputo", 0), new(Guid.NewGuid(), "Beta", "PT", "AB12", "Europe/Lisbon", 1)];

        var json = JsonSerializer.Serialize(lista, SiGestaoJsonContext.Default.IReadOnlyListRespostaEmpresa);
        var lida = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.IReadOnlyListRespostaEmpresa)!;

        using var documento = JsonDocument.Parse(json);
        Assert.Equal(2, documento.RootElement.GetArrayLength());
        Assert.Equal("Beta", documento.RootElement[1].GetProperty("nome").GetString());
        Assert.Equal(lista, lida);
    }

    [Fact]
    public void IdaEVolta_ListaDeRespostaUtilizador_MantemElementosEmCamelCase()
    {
        IReadOnlyList<RespostaUtilizador> lista = [new(Guid.NewGuid(), "Ana", "ana@exemplo.test", true, false, false, 0), new(Guid.NewGuid(), "Rui", "rui@exemplo.test", false, true, true, 5)];

        var json = JsonSerializer.Serialize(lista, SiGestaoJsonContext.Default.IReadOnlyListRespostaUtilizador);
        var lida = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.IReadOnlyListRespostaUtilizador)!;

        using var documento = JsonDocument.Parse(json);
        Assert.Equal(2, documento.RootElement.GetArrayLength());
        Assert.Equal("rui@exemplo.test", documento.RootElement[1].GetProperty("email").GetString());
        Assert.Equal(lista, lida);
    }

    [Fact]
    public void IdaEVolta_PedidoAlterarEmpresa_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoAlterarEmpresa("Empresa nova", "Europe/Lisbon", 3);

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoAlterarEmpresa);
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoAlterarEmpresa);

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal("Empresa nova", raiz.GetProperty("nome").GetString());
        Assert.Equal("Europe/Lisbon", raiz.GetProperty("fuso").GetString());
        Assert.Equal(3, raiz.GetProperty("versao").GetInt32());
        Assert.Equal(pedido, lido);
    }

    [Fact]
    public void IdaEVolta_RespostaPermissao_MantemValoresEmCamelCase()
    {
        var resposta = new RespostaPermissao("Perfis.Gerir", "Criar, alterar e apagar perfis");

        var json = JsonSerializer.Serialize(resposta, SiGestaoJsonContext.Default.RespostaPermissao);
        var lida = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.RespostaPermissao);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal("Perfis.Gerir", documento.RootElement.GetProperty("codigo").GetString());
        Assert.Equal("Criar, alterar e apagar perfis", documento.RootElement.GetProperty("descricao").GetString());
        Assert.Equal(resposta, lida);
    }

    [Fact]
    public void IdaEVolta_PedidoCriarPerfil_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoCriarPerfil("Contabilidade", ["Perfis.Gerir", "Acessos.Gerir"]);

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoCriarPerfil);
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoCriarPerfil)!;

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal("Contabilidade", raiz.GetProperty("nome").GetString());
        Assert.Equal(2, raiz.GetProperty("permissoes").GetArrayLength());
        Assert.Equal("Acessos.Gerir", raiz.GetProperty("permissoes")[1].GetString());

        // A igualdade do record compara a lista por referência: comparam-se os campos e os elementos.
        Assert.Equal(pedido.Nome, lido.Nome);
        Assert.Equal(pedido.Permissoes, lido.Permissoes);
    }

    [Fact]
    public void IdaEVolta_PedidoAlterarPerfil_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoAlterarPerfil("Contabilidade", ["Perfis.Gerir"], 5);

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoAlterarPerfil);
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoAlterarPerfil)!;

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal("Contabilidade", raiz.GetProperty("nome").GetString());
        Assert.Equal("Perfis.Gerir", raiz.GetProperty("permissoes")[0].GetString());
        Assert.Equal(5, raiz.GetProperty("versao").GetInt32());
        Assert.Equal(pedido.Nome, lido.Nome);
        Assert.Equal(pedido.Permissoes, lido.Permissoes);
        Assert.Equal(pedido.Versao, lido.Versao);
    }

    [Fact]
    public void IdaEVolta_RespostaPerfil_MantemValoresEmCamelCase()
    {
        var resposta = new RespostaPerfil(Guid.NewGuid(), "Administrador", true, ["Acessos.Gerir", "Perfis.Gerir"], 2);

        var json = JsonSerializer.Serialize(resposta, SiGestaoJsonContext.Default.RespostaPerfil);
        var lida = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.RespostaPerfil)!;

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal(resposta.Id, raiz.GetProperty("id").GetGuid());
        Assert.Equal("Administrador", raiz.GetProperty("nome").GetString());
        Assert.True(raiz.GetProperty("administrador").GetBoolean());
        Assert.Equal("Perfis.Gerir", raiz.GetProperty("permissoes")[1].GetString());
        Assert.Equal(2, raiz.GetProperty("versao").GetInt32());
        Assert.Equal(resposta.Id, lida.Id);
        Assert.Equal(resposta.Nome, lida.Nome);
        Assert.Equal(resposta.Administrador, lida.Administrador);
        Assert.Equal(resposta.Permissoes, lida.Permissoes);
        Assert.Equal(resposta.Versao, lida.Versao);
    }

    [Fact]
    public void IdaEVolta_ListaDeRespostaPermissao_MantemElementosEmCamelCase()
    {
        IReadOnlyList<RespostaPermissao> lista = [new("Empresa.Alterar", "Alterar o nome e o fuso da empresa"), new("Perfis.Gerir", "Criar, alterar e apagar perfis")];

        var json = JsonSerializer.Serialize(lista, SiGestaoJsonContext.Default.IReadOnlyListRespostaPermissao);
        var lida = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.IReadOnlyListRespostaPermissao)!;

        using var documento = JsonDocument.Parse(json);
        Assert.Equal(2, documento.RootElement.GetArrayLength());
        Assert.Equal("Perfis.Gerir", documento.RootElement[1].GetProperty("codigo").GetString());
        Assert.Equal(lista, lida);
    }

    [Fact]
    public void IdaEVolta_ListaDeRespostaPerfil_MantemElementosEmCamelCase()
    {
        IReadOnlyList<RespostaPerfil> lista = [new(Guid.NewGuid(), "Administrador", true, ["Perfis.Gerir"], 1), new(Guid.NewGuid(), "Consulta", false, [], 4)];

        var json = JsonSerializer.Serialize(lista, SiGestaoJsonContext.Default.IReadOnlyListRespostaPerfil);
        var lida = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.IReadOnlyListRespostaPerfil)!;

        using var documento = JsonDocument.Parse(json);
        Assert.Equal(2, documento.RootElement.GetArrayLength());
        Assert.Equal("Consulta", documento.RootElement[1].GetProperty("nome").GetString());
        Assert.Equal(lista.Select(p => p.Id), lida.Select(p => p.Id));
        Assert.Equal(lista.Select(p => p.Permissoes.Count), lida.Select(p => p.Permissoes.Count));
    }

    [Fact]
    public void IdaEVolta_PedidoDarAcesso_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoDarAcesso("ana@exemplo.test", Guid.NewGuid());

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoDarAcesso);
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoDarAcesso);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal("ana@exemplo.test", documento.RootElement.GetProperty("email").GetString());
        Assert.Equal(pedido.PerfilId, documento.RootElement.GetProperty("perfilId").GetGuid());
        Assert.Equal(pedido, lido);
    }

    [Fact]
    public void IdaEVolta_PedidoMudarAcesso_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoMudarAcesso(Guid.NewGuid(), 3);

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoMudarAcesso);
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoMudarAcesso);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal(pedido.PerfilId, documento.RootElement.GetProperty("perfilId").GetGuid());
        Assert.Equal(3, documento.RootElement.GetProperty("versao").GetInt32());
        Assert.Equal(pedido, lido);
    }

    [Fact]
    public void IdaEVolta_RespostaAcesso_MantemValoresEmCamelCase()
    {
        var resposta = new RespostaAcesso(Guid.NewGuid(), Guid.NewGuid(), "Ana", "ana@exemplo.test", Guid.NewGuid(), "Contabilidade", true, 2);

        var json = JsonSerializer.Serialize(resposta, SiGestaoJsonContext.Default.RespostaAcesso);
        var lida = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.RespostaAcesso);

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal(8, raiz.EnumerateObject().Count());
        Assert.Equal(resposta.Id, raiz.GetProperty("id").GetGuid());
        Assert.Equal(resposta.UtilizadorId, raiz.GetProperty("utilizadorId").GetGuid());
        Assert.Equal("Ana", raiz.GetProperty("nome").GetString());
        Assert.Equal("ana@exemplo.test", raiz.GetProperty("email").GetString());
        Assert.Equal(resposta.PerfilId, raiz.GetProperty("perfilId").GetGuid());
        Assert.Equal("Contabilidade", raiz.GetProperty("perfil").GetString());
        Assert.True(raiz.GetProperty("administrador").GetBoolean());
        Assert.Equal(2, raiz.GetProperty("versao").GetInt32());
        Assert.Equal(resposta, lida);
    }

    [Fact]
    public void IdaEVolta_ListaDeRespostaAcesso_MantemElementosEmCamelCase()
    {
        IReadOnlyList<RespostaAcesso> lista =
        [
            new(Guid.NewGuid(), Guid.NewGuid(), "Ana", "ana@exemplo.test", Guid.NewGuid(), "Administrador", true, 1),
            new(Guid.NewGuid(), Guid.NewGuid(), "Rui", "rui@exemplo.test", Guid.NewGuid(), "Consulta", false, 4),
        ];

        var json = JsonSerializer.Serialize(lista, SiGestaoJsonContext.Default.IReadOnlyListRespostaAcesso);
        var lida = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.IReadOnlyListRespostaAcesso)!;

        using var documento = JsonDocument.Parse(json);
        Assert.Equal(2, documento.RootElement.GetArrayLength());
        Assert.Equal("Consulta", documento.RootElement[1].GetProperty("perfil").GetString());
        Assert.Equal(lista, lida);
    }

    [Theory]
    [InlineData("{\"nome\":\"Ana\",\"administradorInstalacao\":false,\"versao\":1}")]
    [InlineData("{\"nome\":\"Ana\",\"activo\":true,\"versao\":1}")]
    [InlineData("{\"nome\":\"Ana\",\"activo\":true,\"administradorInstalacao\":false}")]
    public void Desserializar_PedidoAlterarUtilizadorSemCampoObrigatorio_LancaJsonException(string json) =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoAlterarUtilizador));

    [Fact]
    public void IdaEVolta_Convites_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoConvidar("ana@exemplo.test", Guid.NewGuid());
        var resposta = new RespostaConvite(Guid.NewGuid(), "ana@exemplo.test", Guid.NewGuid(), "Consulta", "Pendente", new DateTime(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc), Guid.NewGuid(), "Rui", 1);
        IReadOnlyList<RespostaConvite> lista = [resposta, resposta with { PerfilId = null, Perfil = null, Estado = "Cancelado" }];

        var jsonPedido = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoConvidar);
        var jsonResposta = JsonSerializer.Serialize(resposta, SiGestaoJsonContext.Default.RespostaConvite);
        var jsonLista = JsonSerializer.Serialize(lista, SiGestaoJsonContext.Default.IReadOnlyListRespostaConvite);

        using var documentoPedido = JsonDocument.Parse(jsonPedido);
        Assert.Equal("ana@exemplo.test", documentoPedido.RootElement.GetProperty("email").GetString());
        Assert.Equal(pedido.PerfilId, documentoPedido.RootElement.GetProperty("perfilId").GetGuid());
        Assert.Equal(pedido, JsonSerializer.Deserialize(jsonPedido, SiGestaoJsonContext.Default.PedidoConvidar));
        using var documentoResposta = JsonDocument.Parse(jsonResposta);
        var raiz = documentoResposta.RootElement;
        Assert.Equal(9, raiz.EnumerateObject().Count());
        Assert.Equal(resposta.Id, raiz.GetProperty("id").GetGuid());
        Assert.Equal("Consulta", raiz.GetProperty("perfil").GetString());
        Assert.Equal("Pendente", raiz.GetProperty("estado").GetString());
        Assert.Equal(resposta.ExpiraEm, raiz.GetProperty("expiraEm").GetDateTime());
        Assert.Equal(resposta.ConvidadoPorId, raiz.GetProperty("convidadoPorId").GetGuid());
        Assert.Equal("Rui", raiz.GetProperty("convidadoPor").GetString());
        Assert.Equal(1, raiz.GetProperty("versao").GetInt32());
        Assert.Equal(resposta, JsonSerializer.Deserialize(jsonResposta, SiGestaoJsonContext.Default.RespostaConvite));
        Assert.Equal(lista, JsonSerializer.Deserialize(jsonLista, SiGestaoJsonContext.Default.IReadOnlyListRespostaConvite));
    }

    [Fact]
    public void Desserializar_PedidoConvidarSemPerfil_LancaJsonException() =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("{\"email\":\"ana@exemplo.test\"}", SiGestaoJsonContext.Default.PedidoConvidar));

    [Fact]
    public void IdaEVolta_PedidoAceitarConvite_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoAceitarConvite("token-do-link", "Ana", "palavra-passe-123");

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoAceitarConvite);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal(["token", "nome", "palavraPasse", "externo"], documento.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal("token-do-link", documento.RootElement.GetProperty("token").GetString());
        Assert.Equal("Ana", documento.RootElement.GetProperty("nome").GetString());
        Assert.Equal("palavra-passe-123", documento.RootElement.GetProperty("palavraPasse").GetString());
        Assert.Equal(JsonValueKind.Null, documento.RootElement.GetProperty("externo").ValueKind);
        Assert.Equal(pedido, JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoAceitarConvite));
    }

    [Fact]
    public void IdaEVolta_PedidoAceitarConviteComExterno_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoAceitarConvite("token-do-link", "Ana", null, new PedidoAssociarLoginExterno("Google", "token-do-fornecedor", "nonce-emitido"));

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoAceitarConvite);

        using var documento = JsonDocument.Parse(json);
        var externo = documento.RootElement.GetProperty("externo");
        Assert.Equal(["fornecedor", "token", "nonce"], externo.EnumerateObject().Select(p => p.Name));
        Assert.Equal("Google", externo.GetProperty("fornecedor").GetString());
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoAceitarConvite)!;
        Assert.Equal(pedido.Externo, lido.Externo);
        Assert.Null(lido.PalavraPasse);
    }

    [Fact]
    public void IdaEVolta_PedidoRegisto_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoRegisto("ana@exemplo.test");

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoRegisto);

        using var documento = JsonDocument.Parse(json);
        Assert.Single(documento.RootElement.EnumerateObject());
        Assert.Equal("ana@exemplo.test", documento.RootElement.GetProperty("email").GetString());
        Assert.Equal(pedido, JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoRegisto));
    }

    [Fact]
    public void IdaEVolta_PedidoConcluirRegisto_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoConcluirRegisto("token-do-link", "Ana", "palavra-passe-123", "Empresa Nova", "MZ", "400123456", "Africa/Maputo");

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoConcluirRegisto);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal(7, documento.RootElement.EnumerateObject().Count());
        Assert.Equal("token-do-link", documento.RootElement.GetProperty("token").GetString());
        Assert.Equal("Ana", documento.RootElement.GetProperty("nome").GetString());
        Assert.Equal("palavra-passe-123", documento.RootElement.GetProperty("palavraPasse").GetString());
        Assert.Equal("Empresa Nova", documento.RootElement.GetProperty("nomeEmpresa").GetString());
        Assert.Equal("MZ", documento.RootElement.GetProperty("pais").GetString());
        Assert.Equal("400123456", documento.RootElement.GetProperty("numeroFiscal").GetString());
        Assert.Equal("Africa/Maputo", documento.RootElement.GetProperty("fuso").GetString());
        Assert.Equal(pedido, JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoConcluirRegisto));
    }

    [Fact]
    public void IdaEVolta_RespostaMetodosAutenticacao_MantemValoresEmCamelCase()
    {
        var resposta = new RespostaMetodosAutenticacao(true, true, [new("Google", ["cliente-1", "cliente-2"]), new("Apple", ["mz.co.exemplo.app"])]);

        var json = JsonSerializer.Serialize(resposta, SiGestaoJsonContext.Default.RespostaMetodosAutenticacao);
        var lida = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.RespostaMetodosAutenticacao);

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal(3, raiz.EnumerateObject().Count());
        Assert.True(raiz.GetProperty("palavraPasse").GetBoolean());
        Assert.True(raiz.GetProperty("chavesAcesso").GetBoolean());
        var fornecedores = raiz.GetProperty("fornecedores").EnumerateArray().ToList();
        Assert.Equal(2, fornecedores.Count);
        Assert.Equal(2, fornecedores[0].EnumerateObject().Count());
        Assert.Equal("Google", fornecedores[0].GetProperty("fornecedor").GetString());
        Assert.Equal(["cliente-1", "cliente-2"], fornecedores[0].GetProperty("clientIds").EnumerateArray().Select(e => e.GetString()));
        Assert.NotNull(lida);
        Assert.True(lida.PalavraPasse);
        Assert.True(lida.ChavesAcesso);
        Assert.Equal("Apple", lida.Fornecedores[1].Fornecedor);
        Assert.Equal(["mz.co.exemplo.app"], lida.Fornecedores[1].ClientIds);
    }

    [Fact]
    public void IdaEVolta_RespostaNonceExterno_MantemValorEmCamelCase()
    {
        var resposta = new RespostaNonceExterno("nonce-protegido");

        var json = JsonSerializer.Serialize(resposta, SiGestaoJsonContext.Default.RespostaNonceExterno);
        var lida = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.RespostaNonceExterno);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal(["nonce"], documento.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal("nonce-protegido", documento.RootElement.GetProperty("nonce").GetString());
        Assert.Equal(resposta, lida);
    }

    [Fact]
    public void IdaEVolta_RespostaOpcoesChaveAcesso_MantemObjectoEmCamelCase()
    {
        using var opcoes = JsonDocument.Parse("{\"challenge\":\"abc\",\"rp\":{\"id\":\"exemplo.co.mz\"}}");
        var resposta = new RespostaOpcoesChaveAcesso(opcoes.RootElement.Clone(), "estado-protegido");

        var json = JsonSerializer.Serialize(resposta, SiGestaoJsonContext.Default.RespostaOpcoesChaveAcesso);
        var lida = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.RespostaOpcoesChaveAcesso)!;

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal(["opcoes", "estado"], raiz.EnumerateObject().Select(p => p.Name));
        Assert.Equal(JsonValueKind.Object, raiz.GetProperty("opcoes").ValueKind);
        Assert.Equal("exemplo.co.mz", raiz.GetProperty("opcoes").GetProperty("rp").GetProperty("id").GetString());
        Assert.Equal("estado-protegido", raiz.GetProperty("estado").GetString());
        Assert.Equal("abc", lida.Opcoes.GetProperty("challenge").GetString());
        Assert.Equal("estado-protegido", lida.Estado);
    }

    [Fact]
    public void IdaEVolta_PedidoRegistarChaveAcesso_MantemObjectoEmCamelCase()
    {
        using var credencial = JsonDocument.Parse("{\"id\":\"xyz\",\"type\":\"public-key\"}");
        var pedido = new PedidoRegistarChaveAcesso(credencial.RootElement.Clone(), "estado-protegido", "Telemóvel");

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoRegistarChaveAcesso);
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoRegistarChaveAcesso)!;

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal(["credencial", "estado", "nome"], raiz.EnumerateObject().Select(p => p.Name));
        Assert.Equal("xyz", raiz.GetProperty("credencial").GetProperty("id").GetString());
        Assert.Equal("estado-protegido", raiz.GetProperty("estado").GetString());
        Assert.Equal("Telemóvel", raiz.GetProperty("nome").GetString());
        Assert.Equal("xyz", lido.Credencial.GetProperty("id").GetString());
        Assert.Equal("estado-protegido", lido.Estado);
        Assert.Equal("Telemóvel", lido.Nome);
    }

    [Fact]
    public void IdaEVolta_PedidoEntrarChaveAcesso_MantemObjectoEmCamelCase()
    {
        using var credencial = JsonDocument.Parse("{\"id\":\"xyz\",\"type\":\"public-key\"}");
        var pedido = new PedidoEntrarChaveAcesso(credencial.RootElement.Clone(), "estado-protegido");

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoEntrarChaveAcesso);
        var lido = JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoEntrarChaveAcesso)!;

        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        Assert.Equal(["credencial", "estado"], raiz.EnumerateObject().Select(p => p.Name));
        Assert.Equal("xyz", raiz.GetProperty("credencial").GetProperty("id").GetString());
        Assert.Equal("estado-protegido", raiz.GetProperty("estado").GetString());
        Assert.Equal("xyz", lido.Credencial.GetProperty("id").GetString());
        Assert.Equal("estado-protegido", lido.Estado);
    }

    [Fact]
    public void IdaEVolta_PedidoRenomearChaveAcesso_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoRenomearChaveAcesso("Portátil");

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoRenomearChaveAcesso);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal(["nome"], documento.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal("Portátil", documento.RootElement.GetProperty("nome").GetString());
        Assert.Equal(pedido, JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoRenomearChaveAcesso));
    }

    [Fact]
    public void IdaEVolta_RespostaChaveAcessoEListaDeChaves_MantemValoresEmCamelCase()
    {
        var criada = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
        var chave = new RespostaChaveAcesso(Guid.NewGuid(), "Telemóvel", criada, null);

        var jsonChave = JsonSerializer.Serialize(chave, SiGestaoJsonContext.Default.RespostaChaveAcesso);
        var jsonLista = JsonSerializer.Serialize<IReadOnlyList<RespostaChaveAcesso>>([chave], SiGestaoJsonContext.Default.IReadOnlyListRespostaChaveAcesso);

        Assert.Equal(chave, JsonSerializer.Deserialize(jsonChave, SiGestaoJsonContext.Default.RespostaChaveAcesso));
        using var documento = JsonDocument.Parse(jsonLista);
        var primeira = documento.RootElement.EnumerateArray().Single();
        Assert.Equal(["id", "nome", "criadaEm", "ultimaUtilizacaoEm"], primeira.EnumerateObject().Select(p => p.Name));
        Assert.Equal(chave, Assert.Single(JsonSerializer.Deserialize(jsonLista, SiGestaoJsonContext.Default.IReadOnlyListRespostaChaveAcesso)!));
    }

    [Fact]
    public void IdaEVolta_PedidoAssociarLoginExterno_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoAssociarLoginExterno("Google", "token-do-fornecedor", "nonce-emitido");

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoAssociarLoginExterno);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal(["fornecedor", "token", "nonce"], documento.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(pedido, JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoAssociarLoginExterno));
    }

    [Fact]
    public void IdaEVolta_ListaDeRespostaLoginExterno_MantemValoresEmCamelCase()
    {
        var criado = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
        var login = new RespostaLoginExterno(Guid.NewGuid(), "Google", "ana@exemplo.test", criado, null);

        var json = JsonSerializer.Serialize<IReadOnlyList<RespostaLoginExterno>>([login], SiGestaoJsonContext.Default.IReadOnlyListRespostaLoginExterno);

        using var documento = JsonDocument.Parse(json);
        var primeiro = documento.RootElement.EnumerateArray().Single();
        Assert.Equal(["id", "fornecedor", "email", "criadoEm", "ultimaUtilizacaoEm"], primeiro.EnumerateObject().Select(p => p.Name));
        Assert.Equal(login, Assert.Single(JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.IReadOnlyListRespostaLoginExterno)!));
    }

    [Fact]
    public void IdaEVolta_PedidoEntrarExterno_MantemValoresEmCamelCase()
    {
        var pedido = new PedidoEntrarExterno("Google", "token-do-fornecedor", "nonce-emitido", "Ana Externa");

        var json = JsonSerializer.Serialize(pedido, SiGestaoJsonContext.Default.PedidoEntrarExterno);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal(["fornecedor", "token", "nonce", "nome"], documento.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(pedido, JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.PedidoEntrarExterno));
    }

    [Fact]
    public void IdaEVolta_RespostaRegistoExterno_MantemValoresEmCamelCase()
    {
        var resposta = new RespostaRegistoExterno("token-do-registo", "ana@gmail.com", "Ana Externa");

        var json = JsonSerializer.Serialize(resposta, SiGestaoJsonContext.Default.RespostaRegistoExterno);

        using var documento = JsonDocument.Parse(json);
        Assert.Equal(["token", "email", "nome"], documento.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(resposta, JsonSerializer.Deserialize(json, SiGestaoJsonContext.Default.RespostaRegistoExterno));
    }
}
