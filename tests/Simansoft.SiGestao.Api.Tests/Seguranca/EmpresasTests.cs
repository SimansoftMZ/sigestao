using System.Text.Json;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class EmpresasTests(ContentoresSgbd contentores)
{
    public enum XEmpresa
    {
        SemXEmpresa,
        ComXEmpresa,
    }

    public enum Invalido
    {
        CampoNulo,
        PaisInvalido,
        NumeroFiscalInvalido,
        FusoDesconhecido,
        NomeComNulo,
    }

    private const string Rota = "/v1/seguranca/empresas";

    public static IEnumerable<TheoryDataRow<string, XEmpresa>> CasosXEmpresa => Sgbds.Com(XEmpresa.SemXEmpresa, XEmpresa.ComXEmpresa);

    public static IEnumerable<TheoryDataRow<string, Invalido>> CasosInvalidos =>
        Sgbds.Com(Invalido.CampoNulo, Invalido.PaisInvalido, Invalido.NumeroFiscalInvalido, Invalido.FusoDesconhecido, Invalido.NomeComNulo);

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ListarEmpresas_Administrador_DevolveTodasPorNome(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (administrador, acesso) = await host.EntrarComoAdministradorAsync();
        var outro = await host.CriarUtilizadorAsync();

        // A Beta cria-se primeiro, para a ordem pelo nome não coincidir com a ordem de criação; a Alfa não é do administrador.
        var beta = await host.CriarEmpresaAsync(administrador.Id, $"Beta {Guid.NewGuid():N}");
        var alfa = await host.CriarEmpresaAsync(outro.Id, $"Alfa {Guid.NewGuid():N}");

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, acesso);

        Assert.Equal(200, (int)resposta.StatusCode);
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var lista = JsonSerializer.Deserialize(texto, SiGestaoJsonContext.Default.IReadOnlyListRespostaEmpresa)!;
        var posicaoAlfa = lista.ToList().FindIndex(e => e.Id == alfa);
        var posicaoBeta = lista.ToList().FindIndex(e => e.Id == beta);
        Assert.True(posicaoAlfa >= 0);
        Assert.True(posicaoBeta > posicaoAlfa);
        Assert.StartsWith("Alfa ", lista[posicaoAlfa].Nome, StringComparison.Ordinal);
        Assert.Equal("PT", lista[posicaoAlfa].Pais);
        Assert.NotEmpty(lista[posicaoAlfa].NumeroFiscal);
        Assert.Equal("Africa/Maputo", lista[posicaoAlfa].Fuso);
        using var documento = JsonDocument.Parse(texto);
        Assert.All(documento.RootElement.EnumerateArray(), e => Assert.Equal(6, e.EnumerateObject().Count()));
    }

    [Theory]
    [MemberData(nameof(CasosXEmpresa))]
    public async Task CriarEmpresa_Valida_GravaEmpresaPerfilAdministradorEAcesso(string sgbd, XEmpresa xEmpresa)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (administrador, acesso) = await host.EntrarComoAdministradorAsync();
        var indicado = await host.CriarUtilizadorAsync();
        var existente = await host.CriarEmpresaAsync(administrador.Id);
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        var nome = $"Nova {Guid.NewGuid():N}";

        host.Cliente.DefaultRequestHeaders.Add(IpTeste.Cabecalho, "203.0.113.21");

        // Com X-Empresa, o contexto do pedido tem empresa activa; a criação não pode depender dele.
        using var resposta = await host.PedidoAsync(
            HttpMethod.Post,
            Rota,
            acesso,
            xEmpresa == XEmpresa.ComXEmpresa ? existente.ToString() : default,
            HostApi.CorpoCriarEmpresa(nome, "PT", numeroFiscal, "Africa/Maputo", indicado.Id));

        Assert.Equal(201, (int)resposta.StatusCode);
        var criada = JsonSerializer.Deserialize(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaEmpresa)!;
        Assert.NotEqual(Guid.Empty, criada.Id);
        Assert.Equal(nome, criada.Nome);
        Assert.Equal("PT", criada.Pais);
        Assert.Equal(numeroFiscal.ToUpperInvariant(), criada.NumeroFiscal);
        Assert.Equal("Africa/Maputo", criada.Fuso);
        Assert.Equal(1, criada.Versao);

        var (acessoIndicado, _) = await host.ObterTokensAsync(indicado);
        using var eu = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acessoIndicado);
        var dados = JsonSerializer.Deserialize(await eu.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaEu)!;
        var daEmpresa = Assert.Single(dados.Empresas, e => e.Id == criada.Id);
        Assert.Equal("Administrador", daEmpresa.Perfil);
        Assert.True(daEmpresa.Administrador);

        // Os dois âmbitos da criação gravam com o contexto de auditoria do pedido.
        var registos = await host.LerRegistosAsync(r => r.EmpresaId == criada.Id);
        Assert.Contains(registos, r => r.Entidade == "Empresa" && r.Accao == "Criacao");
        Assert.Contains(registos, r => r.Entidade == "Perfil" && r.Accao == "Criacao");
        Assert.Contains(registos, r => r.Entidade == "Acesso" && r.Accao == "Criacao");
        Assert.All(registos, r =>
        {
            Assert.Equal("Api", r.Origem);
            Assert.Equal(administrador.Id, r.AutorId);
            Assert.Equal("203.0.113.21", r.Ip);
        });
        Assert.Single(registos.Select(r => r.Correlacao).Distinct());
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CriarEmpresa_UtilizadorInexistente_Responde404ENaoGrava(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var numeroFiscal = HostApi.NovoNumeroFiscal();

        using var resposta = await host.PedidoAsync(HttpMethod.Post, Rota, acesso, corpo: HostApi.CorpoCriarEmpresa("Empresa", "PT", numeroFiscal, "Africa/Maputo", Guid.NewGuid()));

        await HostApi.ConferirProblemaAsync(resposta, 404, "O utilizador não existe.");
        Assert.Empty(await host.LerEmpresasAsync("PT", numeroFiscal.ToUpperInvariant()));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CriarEmpresa_NumeroFiscalRepetido_Responde409(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (administrador, acesso) = await host.EntrarComoAdministradorAsync();
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        using var primeira = await host.PedidoAsync(HttpMethod.Post, Rota, acesso, corpo: HostApi.CorpoCriarEmpresa("Empresa", "PT", numeroFiscal.ToUpperInvariant(), "Africa/Maputo", administrador.Id));
        Assert.Equal(201, (int)primeira.StatusCode);

        using var segunda = await host.PedidoAsync(HttpMethod.Post, Rota, acesso, corpo: HostApi.CorpoCriarEmpresa("Outra", "PT", numeroFiscal.ToLowerInvariant(), "Africa/Maputo", administrador.Id));

        await HostApi.ConferirProblemaAsync(segunda, 409, "Já existe uma empresa com este número fiscal neste país.");
        Assert.Single(await host.LerEmpresasAsync("PT", numeroFiscal.ToUpperInvariant()));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task CriarEmpresa_EmSimultaneo_UmCriaEOutroResponde409(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (administrador, acesso) = await host.EntrarComoAdministradorAsync();
        var numeroFiscal = HostApi.NovoNumeroFiscal();

        var respostas = await Task.WhenAll(
            host.PedidoAsync(HttpMethod.Post, Rota, acesso, corpo: HostApi.CorpoCriarEmpresa("Primeira", "PT", numeroFiscal, "Africa/Maputo", administrador.Id)),
            host.PedidoAsync(HttpMethod.Post, Rota, acesso, corpo: HostApi.CorpoCriarEmpresa("Segunda", "PT", numeroFiscal, "Africa/Maputo", administrador.Id)));
        try
        {
            Assert.Equal([201, 409], respostas.Select(r => (int)r.StatusCode).Order().ToList());
            Assert.Single(await host.LerEmpresasAsync("PT", numeroFiscal.ToUpperInvariant()));
        }
        finally
        {
            foreach (var resposta in respostas)
            {
                resposta.Dispose();
            }
        }
    }

    [Theory]
    [MemberData(nameof(CasosInvalidos))]
    public async Task CriarEmpresa_DadosInvalidos_Responde400ENaoGrava(string sgbd, Invalido caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (administrador, acesso) = await host.EntrarComoAdministradorAsync();
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        var (corpo, mensagem) = caso switch
        {
            Invalido.CampoNulo => (HostApi.CorpoCriarEmpresa(null, "PT", numeroFiscal, "Africa/Maputo", administrador.Id), "Indique o nome, o país, o número fiscal e o fuso."),
            Invalido.PaisInvalido => (HostApi.CorpoCriarEmpresa("Empresa", "pt", numeroFiscal, "Africa/Maputo", administrador.Id), "O país deve ser um código ISO de duas letras maiúsculas."),
            Invalido.NumeroFiscalInvalido => (HostApi.CorpoCriarEmpresa("Empresa", "MZ", "000000000", "Africa/Maputo", administrador.Id), "O número fiscal é inválido para o país."),
            Invalido.FusoDesconhecido => (HostApi.CorpoCriarEmpresa("Empresa", "PT", numeroFiscal, "Marte/Olimpo", administrador.Id), "O fuso deve ser um identificador IANA conhecido, com até 50 caracteres."),
            _ => (HostApi.CorpoCriarEmpresa("Empresa\0", "PT", numeroFiscal, "Africa/Maputo", administrador.Id), "O nome deve ter entre 1 e 200 caracteres."),
        };

        using var resposta = await host.PedidoAsync(HttpMethod.Post, Rota, acesso, corpo: corpo);

        // O detalhe exacto não tem o sufixo « (Parameter '…')» da ArgumentException.
        await HostApi.ConferirProblemaAsync(resposta, 400, mensagem);
        Assert.Empty(await host.LerEmpresasAsync("PT", numeroFiscal.ToUpperInvariant()));
        Assert.Empty(await host.LerEmpresasAsync("MZ", "000000000"));
    }
}
