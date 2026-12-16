using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class EmpresaActualTests(ContentoresSgbd contentores)
{
    public enum Autor
    {
        Administrador,
        PerfilComEmpresaAlterar,
    }

    public enum Invalido
    {
        CampoNulo,
        NomeVazio,
        NomeComNulo,
        FusoDesconhecido,
    }

    private const string Rota = "/v1/seguranca/empresas/actual";
    private const string MensagemVersao = "A empresa foi alterada entretanto; leia-a de novo.";

    public static IEnumerable<TheoryDataRow<string, Autor>> CasosAutor => Sgbds.Com(Autor.Administrador, Autor.PerfilComEmpresaAlterar);

    public static IEnumerable<TheoryDataRow<string, Invalido>> CasosInvalidos =>
        Sgbds.Com(Invalido.CampoNulo, Invalido.NomeVazio, Invalido.NomeComNulo, Invalido.FusoDesconhecido);

    private static async Task<RespostaEmpresa> LerRespostaAsync(HttpResponseMessage resposta) =>
        JsonSerializer.Deserialize(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), SiGestaoJsonContext.Default.RespostaEmpresa)!;

    /// <summary>Empresa nova com o administrador e um utilizador cujo perfil tem as permissões indicadas.</summary>
    private static async Task<(Guid Empresa, string AcessoAdministrador, string AcessoUtilizador)> PrepararAsync(HostApi host, params string[] permissoes)
    {
        var administrador = await host.CriarUtilizadorAsync();
        var outro = await host.CriarUtilizadorAsync();
        var empresa = await host.CriarEmpresaAsync(administrador.Id);
        await host.DarAcessoAsync(empresa, administrador.Id, outro.Id, permissoes);
        var (acessoAdministrador, _) = await host.ObterTokensAsync(administrador);
        var (acessoUtilizador, _) = await host.ObterTokensAsync(outro);
        return (empresa, acessoAdministrador, acessoUtilizador);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task LerEmpresaActual_QualquerAcesso_DevolveAEmpresa(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, _, acesso) = await PrepararAsync(host);
        var gravada = await host.LerEmpresaAsync(empresa);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, acesso, empresa.ToString());

        Assert.Equal(200, (int)resposta.StatusCode);
        var texto = await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var lida = JsonSerializer.Deserialize(texto, SiGestaoJsonContext.Default.RespostaEmpresa)!;
        Assert.Equal(empresa, lida.Id);
        Assert.Equal(gravada.Nome, lida.Nome);
        Assert.Equal("PT", lida.Pais);
        Assert.Equal(gravada.NumeroFiscal, lida.NumeroFiscal);
        Assert.Equal("Africa/Maputo", lida.Fuso);
        Assert.Equal(gravada.Versao, lida.Versao);
        using var documento = JsonDocument.Parse(texto);
        Assert.Equal(6, documento.RootElement.EnumerateObject().Count());
    }

    [Theory]
    [MemberData(nameof(CasosAutor))]
    public async Task AlterarEmpresaActual_ComPermissaoEVersao_AlteraNomeEFuso(string sgbd, Autor autor)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, acessoAdministrador, acessoComPermissao) = await PrepararAsync(host, "Empresa.Alterar");
        var antes = await host.LerEmpresaAsync(empresa);
        var nome = $"Nome novo {Guid.NewGuid():N}";

        using var resposta = await host.PedidoAsync(
            HttpMethod.Put,
            Rota,
            autor == Autor.Administrador ? acessoAdministrador : acessoComPermissao,
            empresa.ToString(),
            HostApi.CorpoAlterarEmpresa(nome, "Europe/Lisbon", antes.Versao));

        Assert.Equal(200, (int)resposta.StatusCode);
        var alterada = await LerRespostaAsync(resposta);
        Assert.Equal(empresa, alterada.Id);
        Assert.Equal(nome, alterada.Nome);
        Assert.Equal("Europe/Lisbon", alterada.Fuso);
        Assert.Equal(antes.Versao + 1, alterada.Versao);
        Assert.Equal(antes.Pais, alterada.Pais);
        Assert.Equal(antes.NumeroFiscal, alterada.NumeroFiscal);
        var gravada = await host.LerEmpresaAsync(empresa);
        Assert.Equal(nome, gravada.Nome);
        Assert.Equal("Europe/Lisbon", gravada.Fuso);
        Assert.Equal(alterada.Versao, gravada.Versao);
        Assert.Equal(antes.Pais, gravada.Pais);
        Assert.Equal(antes.NumeroFiscal, gravada.NumeroFiscal);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarEmpresaActual_SemPermissao_Responde403(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, _, acesso) = await PrepararAsync(host, "Perfis.Gerir");
        var antes = await host.LerEmpresaAsync(empresa);

        using var resposta = await host.PedidoAsync(HttpMethod.Put, Rota, acesso, empresa.ToString(), HostApi.CorpoAlterarEmpresa("Nome novo", "Europe/Lisbon", antes.Versao));

        await HostApi.ConferirProblemaAsync(resposta, 403, "O seu perfil nesta empresa não tem a permissão «Empresa.Alterar».");
        var depois = await host.LerEmpresaAsync(empresa);
        Assert.Equal(antes.Nome, depois.Nome);
        Assert.Equal(antes.Fuso, depois.Fuso);
        Assert.Equal(antes.Versao, depois.Versao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarEmpresaActual_VersaoAntiga_Responde409(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, acesso, _) = await PrepararAsync(host);
        var versao = (await host.LerEmpresaAsync(empresa)).Versao;
        using var primeira = await host.PedidoAsync(HttpMethod.Put, Rota, acesso, empresa.ToString(), HostApi.CorpoAlterarEmpresa("Primeiro", "Europe/Lisbon", versao));
        Assert.Equal(200, (int)primeira.StatusCode);

        using var segunda = await host.PedidoAsync(HttpMethod.Put, Rota, acesso, empresa.ToString(), HostApi.CorpoAlterarEmpresa("Segundo", "Africa/Maputo", versao));

        await HostApi.ConferirProblemaAsync(segunda, 409, MensagemVersao);
        var gravada = await host.LerEmpresaAsync(empresa);
        Assert.Equal("Primeiro", gravada.Nome);
        Assert.Equal("Europe/Lisbon", gravada.Fuso);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task AlterarEmpresaActual_AlteradaEntretanto_Responde409(string sgbd)
    {
        var interceptor = new AntesDeGravar();
        await using var host = await HostApi.CriarAsync(contentores, sgbd, s => s.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(interceptor));
        var (empresa, acesso, _) = await PrepararAsync(host);
        var versao = (await host.LerEmpresaAsync(empresa)).Versao;
        interceptor.Armar<Empresa>(EntityState.Modified, async _ =>
        {
            // Entre a leitura e a gravação, outro contexto muda o nome e a versão da empresa.
            await using var ambito = host.Servicos.CreateAsyncScope();
            await ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>().Set<Empresa>()
                .Where(e => e.Id == empresa)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.Nome, "Rival").SetProperty(e => e.Versao, e => e.Versao + 1), TestContext.Current.CancellationToken);
        });

        using var resposta = await host.PedidoAsync(HttpMethod.Put, Rota, acesso, empresa.ToString(), HostApi.CorpoAlterarEmpresa("Nome novo", "Europe/Lisbon", versao));

        await HostApi.ConferirProblemaAsync(resposta, 409, MensagemVersao);
        var gravada = await host.LerEmpresaAsync(empresa);
        Assert.Equal("Rival", gravada.Nome);
        Assert.Equal("Africa/Maputo", gravada.Fuso);
    }

    [Theory]
    [MemberData(nameof(CasosInvalidos))]
    public async Task AlterarEmpresaActual_DadosInvalidos_Responde400ENaoGrava(string sgbd, Invalido caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (empresa, acesso, _) = await PrepararAsync(host);
        var antes = await host.LerEmpresaAsync(empresa);
        var (corpo, mensagem) = caso switch
        {
            Invalido.CampoNulo => (HostApi.CorpoAlterarEmpresa(null, "Europe/Lisbon", antes.Versao), "Indique o nome e o fuso."),
            Invalido.NomeVazio => (HostApi.CorpoAlterarEmpresa(string.Empty, "Europe/Lisbon", antes.Versao), "O nome deve ter entre 1 e 200 caracteres."),
            Invalido.NomeComNulo => (HostApi.CorpoAlterarEmpresa("Nome\0", "Europe/Lisbon", antes.Versao), "O nome deve ter entre 1 e 200 caracteres."),
            _ => (HostApi.CorpoAlterarEmpresa("Nome novo", "Marte/Olimpo", antes.Versao), "O fuso deve ser um identificador IANA conhecido, com até 50 caracteres."),
        };

        using var resposta = await host.PedidoAsync(HttpMethod.Put, Rota, acesso, empresa.ToString(), corpo);

        await HostApi.ConferirProblemaAsync(resposta, 400, mensagem);
        var depois = await host.LerEmpresaAsync(empresa);
        Assert.Equal(antes.Nome, depois.Nome);
        Assert.Equal(antes.Fuso, depois.Fuso);
        Assert.Equal(antes.Versao, depois.Versao);
    }
}
