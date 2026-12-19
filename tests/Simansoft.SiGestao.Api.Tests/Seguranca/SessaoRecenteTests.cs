using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public class SessaoRecenteTests(ContentoresSgbd contentores)
{
    public enum Bilhete
    {
        Acesso,
        Renovacao,
    }

    private const string Rota = "/v1/teste/sessao-recente";
    private const string MensagemSessao = "Entre de novo para continuar.";
    private const string MensagemForma = "Esta forma de entrar não está configurada nesta instalação.";
    private const string Momento = "momento_entrada";

    public static IEnumerable<TheoryDataRow<string, Bilhete>> CasosBilhete => Sgbds.Com(Bilhete.Acesso, Bilhete.Renovacao);

    private static async Task<(HostApi Host, DateTimeOffset Entrada, string Acesso, string Renovacao)> EntrarAsync(ContentoresSgbd contentores, string sgbd)
    {
        var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var entrada = host.Relogio.Agora;
        var (acesso, renovacao) = await host.ObterTokensAsync(utilizador);
        return (host, entrada, acesso, renovacao);
    }

    private static async Task<string> RenovarAsync(HostApi host, string renovacao)
    {
        using var resposta = await host.RenovarAsync(renovacao);
        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await HostApi.LerAsync(resposta);
        return corpo.RootElement.GetProperty("accessToken").GetString()!;
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SessaoRecente_Aos9Minutos_Passa(string sgbd)
    {
        var (host, entrada, acesso, _) = await EntrarAsync(contentores, sgbd);
        await using var _1 = host;
        host.Relogio.Agora = entrada.AddMinutes(9);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, acesso);

        Assert.Equal(200, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task SessaoRecente_Aos11Minutos_Responde403(string sgbd)
    {
        var (host, entrada, acesso, _) = await EntrarAsync(contentores, sgbd);
        await using var _1 = host;
        host.Relogio.Agora = entrada.AddMinutes(11);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, acesso);

        await HostApi.ConferirProblemaAsync(resposta, 403, MensagemSessao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Renovar_NaoRefrescaOMomento(string sgbd)
    {
        var (host, entrada, _, renovacao) = await EntrarAsync(contentores, sgbd);
        await using var _1 = host;
        host.Relogio.Agora = entrada.AddMinutes(5);
        var novo = await RenovarAsync(host, renovacao);
        host.Relogio.Agora = entrada.AddMinutes(11);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, novo);

        await HostApi.ConferirProblemaAsync(resposta, 403, MensagemSessao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Renovar_AntesDosDezMinutos_TokenNovoPassa(string sgbd)
    {
        var (host, entrada, _, renovacao) = await EntrarAsync(contentores, sgbd);
        await using var _1 = host;
        host.Relogio.Agora = entrada.AddMinutes(5);
        var novo = await RenovarAsync(host, renovacao);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, novo);

        Assert.Equal(200, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(CasosBilhete))]
    public async Task SessaoRecente_TokenSemAfirmacao_Responde403(string sgbd, Bilhete bilhete)
    {
        var (host, _, acesso, renovacao) = await EntrarAsync(contentores, sgbd);
        await using var _1 = host;
        var opcoes = host.Servicos.GetRequiredService<IOptionsMonitor<BearerTokenOptions>>().Get(IdentityConstants.BearerScheme);
        var protector = bilhete == Bilhete.Acesso ? opcoes.BearerTokenProtector : opcoes.RefreshTokenProtector;
        var original = protector.Unprotect(bilhete == Bilhete.Acesso ? acesso : renovacao)!;
        var identidade = (ClaimsIdentity)original.Principal.Identity!;
        foreach (var afirmacao in identidade.FindAll(Momento).ToList())
        {
            identidade.RemoveClaim(afirmacao);
        }

        var semMomento = protector.Protect(new AuthenticationTicket(original.Principal, original.Properties, original.AuthenticationScheme));
        var token = bilhete == Bilhete.Acesso ? semMomento : await RenovarAsync(host, semMomento);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, Rota, token);

        await HostApi.ConferirProblemaAsync(resposta, 403, MensagemSessao);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task FormaEntrada_SemConfiguracao_Responde404(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/forma-entrada");

        await HostApi.ConferirProblemaAsync(resposta, 404, MensagemForma);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task FormaEntrada_ComConfiguracao_Passa(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, configuracao: HostApi.ConfiguracaoFormasEntrada);

        using var resposta = await host.PedidoAsync(HttpMethod.Get, "/v1/teste/forma-entrada");

        Assert.Equal(200, (int)resposta.StatusCode);
    }
}
