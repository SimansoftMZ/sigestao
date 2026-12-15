using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

/// <summary>Exigências comuns às seis rotas do administrador da instalação e o comportamento da estratégia de execução.</summary>
public class InstalacaoTests(ContentoresSgbd contentores)
{
    public enum Rota
    {
        ListarEmpresas,
        CriarEmpresa,
        ListarUtilizadores,
        CriarUtilizador,
        AlterarUtilizador,
        RedefinirPalavraPasse,
    }

    public enum Falha
    {
        CriarEmpresa,
        CriarUtilizador,
    }

    public static IEnumerable<TheoryDataRow<string, Rota>> CasosRota => Sgbds.Com(
        Rota.ListarEmpresas,
        Rota.CriarEmpresa,
        Rota.ListarUtilizadores,
        Rota.CriarUtilizador,
        Rota.AlterarUtilizador,
        Rota.RedefinirPalavraPasse);

    public static IEnumerable<TheoryDataRow<string, Falha>> CasosFalha => Sgbds.Com(Falha.CriarEmpresa, Falha.CriarUtilizador);

    private static Task<HttpResponseMessage> Enviar(HostApi host, Rota rota, string acesso, Guid administradorId)
    {
        var id = Guid.NewGuid();
        return rota switch
        {
            Rota.ListarEmpresas => host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/empresas", acesso),
            Rota.CriarEmpresa => host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/empresas", acesso, corpo: HostApi.CorpoCriarEmpresa("Empresa", "PT", HostApi.NovoNumeroFiscal(), "Africa/Maputo", administradorId)),
            Rota.ListarUtilizadores => host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/utilizadores", acesso),
            Rota.CriarUtilizador => host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/utilizadores", acesso, corpo: HostApi.CorpoCriarUtilizador("Ana", $"{Guid.NewGuid():N}@exemplo.test", "palavra-passe-temporaria")),
            Rota.AlterarUtilizador => host.PedidoAsync(HttpMethod.Put, $"/v1/seguranca/utilizadores/{id}", acesso, corpo: HostApi.CorpoAlterarUtilizador("Ana", true, false, 0)),
            _ => host.PedidoAsync(HttpMethod.Put, $"/v1/seguranca/utilizadores/{id}/palavra-passe", acesso, corpo: HostApi.CorpoRedefinirPalavraPasse("palavra-passe-temporaria")),
        };
    }

    [Theory]
    [MemberData(nameof(CasosRota))]
    public async Task Instalacao_SemMarca_Responde403(string sgbd, Rota rota)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await Enviar(host, rota, acesso, utilizador.Id);

        await HostApi.ConferirProblemaAsync(resposta, 403, "Só um administrador da instalação pode fazer este pedido.");
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Instalacao_XEmpresaSemAcesso_Responde403(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var (_, acesso) = await host.EntrarComoAdministradorAsync();
        var outro = await host.CriarUtilizadorAsync();
        var empresa = await host.CriarEmpresaAsync(outro.Id);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/empresas", acesso, empresa.ToString());

        await HostApi.ConferirProblemaAsync(resposta, 403, "Não tem acesso a esta empresa.");
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Instalacao_RepeticaoAutomatica_GravaDentroDaEstrategia(string sgbd)
    {
        // Base própria: retirar a marca a um administrador activo muda a versão de todos os administradores, o que partia testes paralelos na partilhada.
        await using var host = await HostApi.CriarAsync(contentores, sgbd, repeticao: true, baseNova: true);
        var (administrador, acesso) = await host.EntrarComoAdministradorAsync();
        var outroAdministrador = await host.CriarUtilizadorAsync(administradorInstalacao: true);
        var numeroFiscal = HostApi.NovoNumeroFiscal();

        using var criada = await host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/empresas", acesso, corpo: HostApi.CorpoCriarEmpresa("Empresa", "PT", numeroFiscal, "Africa/Maputo", administrador.Id));
        var versao = (await host.LerUtilizadorAsync(outroAdministrador.Id))!.Versao;
        using var alterada = await host.PedidoAsync(HttpMethod.Put, $"/v1/seguranca/utilizadores/{outroAdministrador.Id}", acesso, corpo: HostApi.CorpoAlterarUtilizador(outroAdministrador.Nome, true, false, versao));

        Assert.Equal(201, (int)criada.StatusCode);
        Assert.Equal(200, (int)alterada.StatusCode);
        Assert.Single(await host.LerEmpresasAsync("PT", numeroFiscal.ToUpperInvariant()));
        Assert.False((await host.LerUtilizadorAsync(outroAdministrador.Id))!.AdministradorInstalacao);
    }

    [Theory]
    [MemberData(nameof(CasosFalha))]
    public async Task Instalacao_FalhaDaBaseSemRepetido_SobeAExcepcao(string sgbd, Falha falha)
    {
        var interceptor = new FalhaGravacao();
        await using var host = await HostApi.CriarAsync(contentores, sgbd, s => s.AddSingleton<IInterceptor>(interceptor));
        var (administrador, acesso) = await host.EntrarComoAdministradorAsync();
        var numeroFiscal = HostApi.NovoNumeroFiscal();
        var email = $"{Guid.NewGuid():N}@exemplo.test";
        if (falha == Falha.CriarEmpresa)
        {
            interceptor.Armar<Empresa>();
        }
        else
        {
            interceptor.Armar<Utilizador>();
        }

        // O TestServer propaga a excepção (num host real seria um 500); não é um 409.
        await Assert.ThrowsAsync<DbUpdateException>(() => falha == Falha.CriarEmpresa
            ? host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/empresas", acesso, corpo: HostApi.CorpoCriarEmpresa("Empresa", "PT", numeroFiscal, "Africa/Maputo", administrador.Id))
            : host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/utilizadores", acesso, corpo: HostApi.CorpoCriarUtilizador("Ana", email, "palavra-passe-temporaria")));

        interceptor.Desarmar();
        Assert.Empty(await host.LerEmpresasAsync("PT", numeroFiscal.ToUpperInvariant()));
        Assert.Equal(0, await host.ContarUtilizadoresAsync(email));
    }
}
