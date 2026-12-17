using System.Net.Http.Json;
using System.Text.RegularExpressions;

using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public partial class ConfirmacaoEmailTests(ContentoresSgbd contentores)
{
    public enum Invalido
    {
        OutroUtilizador,
        Alterado,
        Usado,
        Inexistente,
        Inactivo,
        Vazio,
    }

    private const string RotaPedir = "/v1/seguranca/eu/email/confirmar";
    private const string RotaConfirmar = "/v1/seguranca/autenticacao/confirmar-email";
    private const string MensagemInvalido = "O link de confirmação é inválido ou expirou.";
    private const string PrefixoLink = "https://app.exemplo.test/email/confirmar?utilizador=";

    public static IEnumerable<TheoryDataRow<string, Invalido>> CasosInvalidos =>
        Sgbds.Com(Invalido.OutroUtilizador, Invalido.Alterado, Invalido.Usado, Invalido.Inexistente, Invalido.Inactivo, Invalido.Vazio);

    [GeneratedRegex(@"https://app\.exemplo\.test/email/confirmar\?\S+")]
    private static partial Regex PadraoLink();

    private static Task<HttpResponseMessage> PedirAsync(HostApi host, string acesso) =>
        host.PedidoAsync(HttpMethod.Post, RotaPedir, acesso);

    private static Task<HttpResponseMessage> ConfirmarAsync(HostApi host, Guid id, string token) =>
        host.PedidoAsync(
            HttpMethod.Post,
            RotaConfirmar,
            corpo: JsonContent.Create(new PedidoConfirmarEmail(id, token), SiGestaoJsonContext.Default.PedidoConfirmarEmail));

    private static async Task<MensagemEmail> EsperarAsync(HostApi host)
    {
        var ct = TestContext.Current.CancellationToken;
        return await host.Email!.EsperarAsync(ct).WaitAsync(TimeSpan.FromSeconds(10), ct);
    }

    // Link como está no texto da mensagem e os seus parâmetros já desfeitos.
    private static (string Link, string Utilizador, string Token) LerLink(MensagemEmail mensagem)
    {
        var link = PadraoLink().Match(mensagem.Texto).Value;
        Assert.NotEmpty(link);
        var parametros = link[(link.IndexOf('?', StringComparison.Ordinal) + 1)..]
            .Split('&')
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]), StringComparer.Ordinal);
        return (link, parametros["utilizador"], parametros["token"]);
    }

    // Cria um utilizador, entra, pede o link e devolve o utilizador, o acesso e o token do link.
    private static async Task<(Utilizador Utilizador, string Acesso, string Token)> PedirLinkAsync(HostApi host)
    {
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        using var resposta = await PedirAsync(host, acesso);
        Assert.Equal(202, (int)resposta.StatusCode);
        return (utilizador, acesso, LerLink(await EsperarAsync(host)).Token);
    }

    private static async Task EsperarSemMensagemNovaAsync(HostApi host, int esperadas)
    {
        // A fila é assíncrona: dá-lhe tempo para entregar o que lá estiver.
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Equal(esperadas, host.Email!.Mensagens.Count);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task PedirConfirmacao_EmailPorConfirmar_EnviaLink(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await PedirAsync(host, acesso);
        var mensagem = await EsperarAsync(host);

        Assert.Equal(202, (int)resposta.StatusCode);
        Assert.Equal("confirmacao-email", mensagem.Tipo);
        Assert.Equal(utilizador.Email, mensagem.Destinatario);
        var (link, id, token) = LerLink(mensagem);
        Assert.StartsWith($"{PrefixoLink}{utilizador.Id}&token=", link, StringComparison.Ordinal);
        Assert.Equal(utilizador.Id.ToString(), id);
        Assert.NotEmpty(token);
        Assert.Single(host.Email!.Mensagens);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ConfirmarEmail_TokenDoLink_ConfirmaETerminaSessoes(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var (utilizador, acesso, token) = await PedirLinkAsync(host);

        using var resposta = await ConfirmarAsync(host, utilizador.Id, token);

        Assert.Equal(204, (int)resposta.StatusCode);
        Assert.True((await host.LerUtilizadorAsync(utilizador.Id))!.EmailConfirmado);
        using var antigo = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acesso);
        Assert.Equal(401, (int)antigo.StatusCode);
    }

    [Theory]
    [MemberData(nameof(CasosInvalidos))]
    public async Task ConfirmarEmail_TokenInvalido_Responde400(string sgbd, Invalido caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var (utilizador, _, token) = await PedirLinkAsync(host);
        var id = utilizador.Id;
        switch (caso)
        {
            case Invalido.OutroUtilizador:
                (_, _, token) = await PedirLinkAsync(host);
                break;
            case Invalido.Alterado:
                token = (token[0] == 'A' ? 'B' : 'A') + token[1..];
                break;
            case Invalido.Usado:
                using (var primeira = await ConfirmarAsync(host, id, token))
                {
                    Assert.Equal(204, (int)primeira.StatusCode);
                }

                break;
            case Invalido.Inexistente:
                id = Guid.NewGuid();
                break;
            case Invalido.Inactivo:
                await host.DesactivarAsync(id);
                break;
            case Invalido.Vazio:
                token = string.Empty;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(caso), caso, "Caso desconhecido.");
        }

        using var resposta = await ConfirmarAsync(host, id, token);

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemInvalido);
        if (caso != Invalido.Usado)
        {
            Assert.False((await host.LerUtilizadorAsync(utilizador.Id))!.EmailConfirmado);
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ConfirmarEmail_TokenExpirado_Responde400(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(
            contentores,
            sgbd,
            s => s.PostConfigure<OpcoesTokenConfirmacaoEmail>(o => o.TokenLifespan = TimeSpan.Zero),
            email: true);
        var (utilizador, _, token) = await PedirLinkAsync(host);
        await Task.Delay(50, TestContext.Current.CancellationToken);

        using var resposta = await ConfirmarAsync(host, utilizador.Id, token);

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemInvalido);
        Assert.False((await host.LerUtilizadorAsync(utilizador.Id))!.EmailConfirmado);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task PedirConfirmacao_EmailJaConfirmado_Responde409(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var (utilizador, _, token) = await PedirLinkAsync(host);
        using (var confirmada = await ConfirmarAsync(host, utilizador.Id, token))
        {
            Assert.Equal(204, (int)confirmada.StatusCode);
        }

        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var resposta = await PedirAsync(host, acesso);

        await HostApi.ConferirProblemaAsync(resposta, 409, "O email já está confirmado.");
        await EsperarSemMensagemNovaAsync(host, 1);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task PedirConfirmacao_QuartoNaHora_Responde429(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        for (var i = 0; i < 3; i++)
        {
            using var ok = await PedirAsync(host, acesso);
            Assert.Equal(202, (int)ok.StatusCode);
            await EsperarAsync(host);
        }

        using var quarto = await PedirAsync(host, acesso);

        Assert.Equal(429, (int)quarto.StatusCode);
        Assert.True(quarto.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        await EsperarSemMensagemNovaAsync(host, 3);

        host.Relogio.Agora = host.Relogio.Agora.AddHours(1).AddSeconds(1);
        var (novoAcesso, _) = await host.ObterTokensAsync(utilizador);
        using var depois = await PedirAsync(host, novoAcesso);
        Assert.Equal(202, (int)depois.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task PedirConfirmacao_LimitesDeOutros_NaoImpedem(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        var limites = host.Servicos.GetRequiredService<LimitesPedidos>();
        var outraEmpresa = Guid.NewGuid();
        for (var i = 0; i < 3; i++)
        {
            Assert.True(limites.TentarEnvioPublico(utilizador.Email, out _));
            Assert.True(limites.TentarEnvioAutenticado($"{outraEmpresa:N}:{utilizador.Email}", out _));
        }

        using var resposta = await PedirAsync(host, acesso);

        Assert.Equal(202, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ConfirmacaoEmail_SemEnvio_Responde503(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);

        using var pedir = await PedirAsync(host, acesso);
        using var confirmar = await ConfirmarAsync(host, utilizador.Id, "qualquer");

        Assert.Equal(503, (int)pedir.StatusCode);
        Assert.Equal(503, (int)confirmar.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task ConfirmacaoEmail_Logs_SemTokenNemEmail(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        using var pedida = await PedirAsync(host, acesso);
        var (link, _, token) = LerLink(await EsperarAsync(host));
        using var confirmada = await ConfirmarAsync(host, utilizador.Id, token);
        Assert.Equal(204, (int)confirmada.StatusCode);

        var proibidos = new[] { token, Uri.EscapeDataString(token), utilizador.Email, link };
        Assert.All(host.Logs.Registos, r =>
        {
            var texto = $"{r.Mensagem} {r.Excepcao}";
            Assert.All(proibidos, p => Assert.DoesNotContain(p, texto, StringComparison.Ordinal));
        });
    }
}
