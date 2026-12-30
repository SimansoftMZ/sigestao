using System.Net.Http.Json;
using System.Text.RegularExpressions;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests.Seguranca;

public partial class RecuperacaoTests(ContentoresSgbd contentores)
{
    public enum SemMensagem
    {
        Inexistente,
        PorConfirmar,
        Inactivo,
        Ilegivel,
    }

    public enum Invalido
    {
        OutroUtilizador,
        Alterado,
        Usado,
        Inexistente,
        Inactivo,
        Vazio,
        DeConfirmacao,
        PalavraPasseMudada,
    }

    private const string RotaRecuperar = "/v1/seguranca/autenticacao/recuperar";
    private const string RotaRedefinir = "/v1/seguranca/autenticacao/redefinir";
    private const string MensagemInvalido = "O link de recuperação é inválido ou expirou.";
    private const string PrefixoLink = "https://app.exemplo.test/palavra-passe/redefinir?utilizador=";
    private const string PalavraPasseNova = "palavra-passe-nova-1";

    public static IEnumerable<TheoryDataRow<string, SemMensagem>> CasosSemMensagem =>
        Sgbds.Com(SemMensagem.Inexistente, SemMensagem.PorConfirmar, SemMensagem.Inactivo, SemMensagem.Ilegivel);

    public static IEnumerable<TheoryDataRow<string, Invalido>> CasosInvalidos =>
        Sgbds.Com(
            Invalido.OutroUtilizador,
            Invalido.Alterado,
            Invalido.Usado,
            Invalido.Inexistente,
            Invalido.Inactivo,
            Invalido.Vazio,
            Invalido.DeConfirmacao,
            Invalido.PalavraPasseMudada);

    public static IEnumerable<TheoryDataRow<string, bool>> CasosRedefinirComBearer => Sgbds.Com(false, true);

    [GeneratedRegex(@"https://app\.exemplo\.test/palavra-passe/redefinir\?\S+")]
    private static partial Regex PadraoLink();

    private static Task<HttpResponseMessage> RecuperarAsync(HostApi host, string email) =>
        host.PedidoAsync(
            HttpMethod.Post,
            RotaRecuperar,
            corpo: JsonContent.Create(new PedidoRecuperarPalavraPasse(email), SiGestaoJsonContext.Default.PedidoRecuperarPalavraPasse));

    private static Task<HttpResponseMessage> RedefinirAsync(HostApi host, Guid id, string token, string palavraPasse = PalavraPasseNova) =>
        host.PedidoAsync(
            HttpMethod.Post,
            RotaRedefinir,
            corpo: JsonContent.Create(new PedidoConcluirRecuperacao(id, token, palavraPasse), SiGestaoJsonContext.Default.PedidoConcluirRecuperacao));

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

    private static async Task EsperarSemMensagemNovaAsync(HostApi host, int esperadas)
    {
        // A fila é assíncrona: dá-lhe tempo para entregar o que lá estiver.
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Equal(esperadas, host.Email!.Mensagens.Count);
    }

    private static async Task<Utilizador> CriarConfirmadoAsync(HostApi host)
    {
        var utilizador = await host.CriarUtilizadorAsync();
        await host.ConfirmarEmailAsync(utilizador.Id);
        return utilizador;
    }

    // Cria um utilizador confirmado, pede a recuperação e devolve o utilizador e o token do link.
    private static async Task<(Utilizador Utilizador, string Token)> PedirLinkAsync(HostApi host)
    {
        var utilizador = await CriarConfirmadoAsync(host);
        using var resposta = await RecuperarAsync(host, utilizador.Email);
        Assert.Equal(202, (int)resposta.StatusCode);
        return (utilizador, LerLink(await EsperarAsync(host)).Token);
    }

    private static Task<HttpResponseMessage> MudarPalavraPasseAsync(HostApi host, string acesso, string actual, string nova) =>
        host.PedidoAsync(
            HttpMethod.Post,
            "/v1/seguranca/eu/palavra-passe",
            acesso,
            corpo: JsonContent.Create(new PedidoMudarPalavraPasse(actual, nova), SiGestaoJsonContext.Default.PedidoMudarPalavraPasse));

    // Capitalizações diferentes do mesmo email.
    private static string[] Variantes(string email) => [email, email.ToUpperInvariant(), char.ToUpperInvariant(email[0]) + email[1..]];

    private static async Task<List<string>> CabecalhosAsync(HttpResponseMessage resposta) =>
    [
        .. resposta.Headers.Concat(resposta.Content.Headers)
            .Where(h => !string.Equals(h.Key, "Date", StringComparison.OrdinalIgnoreCase))
            .Select(h => $"{h.Key}={string.Join(',', h.Value)}")
            .Order(StringComparer.Ordinal),
        $"corpo={await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}",
    ];

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Recuperar_EmailConfirmado_EnviaLink(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var utilizador = await CriarConfirmadoAsync(host);

        using var resposta = await RecuperarAsync(host, utilizador.Email);
        var mensagem = await EsperarAsync(host);

        Assert.Equal(202, (int)resposta.StatusCode);
        Assert.Equal("recuperacao", mensagem.Tipo);
        Assert.Equal(utilizador.Email, mensagem.Destinatario);
        var (link, id, token) = LerLink(mensagem);
        Assert.StartsWith($"{PrefixoLink}{utilizador.Id}&token=", link, StringComparison.Ordinal);
        Assert.Equal(utilizador.Id.ToString(), id);
        Assert.NotEmpty(token);
        Assert.Single(host.Email!.Mensagens);
    }

    [Theory]
    [MemberData(nameof(CasosSemMensagem))]
    public async Task Recuperar_SemEnvio_Responde202IgualESemMensagem(string sgbd, SemMensagem caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var confirmado = await CriarConfirmadoAsync(host);
        using var referencia = await RecuperarAsync(host, confirmado.Email);
        await EsperarAsync(host);
        var email = $"{Guid.NewGuid():N}@exemplo.test";
        switch (caso)
        {
            case SemMensagem.Inexistente:
                break;
            case SemMensagem.PorConfirmar:
                email = (await host.CriarUtilizadorAsync()).Email;
                break;
            case SemMensagem.Inactivo:
                var inactivo = await CriarConfirmadoAsync(host);
                await host.DesactivarAsync(inactivo.Id);
                email = inactivo.Email;
                break;
            case SemMensagem.Ilegivel:
                email = "ana\0@exemplo.test";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(caso), caso, "Caso desconhecido.");
        }

        using var resposta = await RecuperarAsync(host, email);

        Assert.Equal(202, (int)referencia.StatusCode);
        Assert.Equal(202, (int)resposta.StatusCode);
        Assert.Equal(await CabecalhosAsync(referencia), await CabecalhosAsync(resposta));
        await EsperarSemMensagemNovaAsync(host, 1);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Recuperar_EmailVazio_Responde400(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);

        using var resposta = await RecuperarAsync(host, string.Empty);

        await HostApi.ConferirProblemaAsync(resposta, 400, "Indique o email.");
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Redefinir_TokenDoLink_DefineDesbloqueiaETerminaSessoes(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var utilizador = await CriarConfirmadoAsync(host);
        var (acesso, renovacao) = await host.ObterTokensAsync(utilizador);
        await host.BloquearAsync(utilizador.Id);
        await host.LigarMudarPalavraPasseAsync(utilizador.Id);
        using var pedido = await RecuperarAsync(host, utilizador.Email);
        Assert.Equal(202, (int)pedido.StatusCode);
        var token = LerLink(await EsperarAsync(host)).Token;

        using var resposta = await RedefinirAsync(host, utilizador.Id, token);

        Assert.Equal(204, (int)resposta.StatusCode);
        using var entrada = await host.EntrarAsync(utilizador.Email, PalavraPasseNova);
        Assert.Equal(200, (int)entrada.StatusCode);
        var depois = (await host.LerUtilizadorAsync(utilizador.Id))!;
        Assert.Equal(0, depois.TentativasFalhadas);
        Assert.Null(depois.BloqueadoAte);
        Assert.False(depois.MudarPalavraPasse);
        using var antigo = await host.PedidoAsync(HttpMethod.Get, "/v1/seguranca/eu", acesso);
        Assert.Equal(401, (int)antigo.StatusCode);
        using var renovada = await host.RenovarAsync(renovacao);
        Assert.Equal(401, (int)renovada.StatusCode);
    }

    [Theory]
    [MemberData(nameof(CasosRedefinirComBearer))]
    public async Task Redefinir_TokenDoLink_RegistaIpSemAutor(string sgbd, bool comBearer)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var (utilizador, token) = await PedirLinkAsync(host);
        string? acesso = null;
        if (comBearer)
        {
            (acesso, _) = await host.ObterTokensAsync(await host.CriarUtilizadorAsync());
        }

        var antes = (await host.LerRegistosAsync(r => r.EntidadeId == utilizador.Id)).Select(r => r.Id).ToHashSet();
        host.Cliente.DefaultRequestHeaders.Add(IpTeste.Cabecalho, "203.0.113.23");

        using var resposta = await host.PedidoAsync(
            HttpMethod.Post,
            RotaRedefinir,
            acesso,
            corpo: JsonContent.Create(new PedidoConcluirRecuperacao(utilizador.Id, token, PalavraPasseNova), SiGestaoJsonContext.Default.PedidoConcluirRecuperacao));

        Assert.Equal(204, (int)resposta.StatusCode);
        var registo = Assert.Single(await host.LerRegistosAsync(r => r.EntidadeId == utilizador.Id), r => !antes.Contains(r.Id));
        Assert.Equal("Utilizador", registo.Entidade);
        Assert.Equal("Api", registo.Origem);
        Assert.Equal("203.0.113.23", registo.Ip);
        Assert.Null(registo.AutorId);
        var evento = Assert.Single(await host.LerRegistosAsync(r => r.Accao == "Seguranca.RecuperacaoConcluida" && r.AfectadoId == utilizador.Id));
        Assert.Equal(("203.0.113.23", registo.Correlacao, registo.Momento), (evento.Ip, evento.Correlacao, evento.Momento));
        Assert.Null(evento.AutorId);
        Assert.Null(evento.EmpresaId);
        Assert.Equal("{}", evento.Dados);
    }

    [Theory]
    [MemberData(nameof(CasosInvalidos))]
    public async Task Redefinir_TokenInvalido_Responde400(string sgbd, Invalido caso)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var (utilizador, token) = await PedirLinkAsync(host);
        var id = utilizador.Id;
        switch (caso)
        {
            case Invalido.OutroUtilizador:
                (_, token) = await PedirLinkAsync(host);
                break;
            case Invalido.Alterado:
                token = (token[0] == 'A' ? 'B' : 'A') + token[1..];
                break;
            case Invalido.Usado:
                using (var primeira = await RedefinirAsync(host, id, token))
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
            case Invalido.DeConfirmacao:
                await using (var ambito = host.Servicos.CreateAsyncScope())
                {
                    var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
                    token = await gestor.GenerateEmailConfirmationTokenAsync((await gestor.FindByIdAsync(id.ToString()))!);
                }

                break;
            case Invalido.PalavraPasseMudada:
                var (acesso, _) = await host.ObterTokensAsync(utilizador);
                using (var mudada = await MudarPalavraPasseAsync(host, acesso, HostApi.PalavraPasseDeTeste, "outra-palavra-passe-1"))
                {
                    Assert.Equal(200, (int)mudada.StatusCode);
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(caso), caso, "Caso desconhecido.");
        }

        var hashAntes = (await host.LerUtilizadorAsync(utilizador.Id))!.HashPalavraPasse;

        using var resposta = await RedefinirAsync(host, id, token);

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemInvalido);
        Assert.Equal(hashAntes, (await host.LerUtilizadorAsync(utilizador.Id))!.HashPalavraPasse);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Redefinir_TokenExpirado_Responde400(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(
            contentores,
            sgbd,
            s => s.PostConfigure<OpcoesTokenRecuperacao>(o => o.TokenLifespan = TimeSpan.Zero),
            email: true);
        var (utilizador, token) = await PedirLinkAsync(host);
        await Task.Delay(50, TestContext.Current.CancellationToken);

        using var resposta = await RedefinirAsync(host, utilizador.Id, token);

        await HostApi.ConferirProblemaAsync(resposta, 400, MensagemInvalido);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Redefinir_PalavraPasseCurta_Responde400ETokenContinua(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var (utilizador, token) = await PedirLinkAsync(host);

        using var curta = await RedefinirAsync(host, utilizador.Id, token, "curta");
        using var valida = await RedefinirAsync(host, utilizador.Id, token);

        Assert.Equal(400, (int)curta.StatusCode);
        Assert.Equal(204, (int)valida.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Recuperar_QuartoNaHora_Responde429(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var confirmado = await CriarConfirmadoAsync(host);
        var inexistente = $"{Guid.NewGuid():N}@exemplo.test";
        foreach (var email in new[] { confirmado.Email, inexistente })
        {
            foreach (var variante in Variantes(email))
            {
                using var ok = await RecuperarAsync(host, variante);
                Assert.Equal(202, (int)ok.StatusCode);
            }

            using var quarto = await RecuperarAsync(host, email);
            Assert.Equal(429, (int)quarto.StatusCode);
            Assert.True(quarto.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        }

        await EsperarSemMensagemNovaAsync(host, 3);

        host.Relogio.Agora = host.Relogio.Agora.AddHours(1).AddSeconds(1);
        using var depois = await RecuperarAsync(host, confirmado.Email);
        Assert.Equal(202, (int)depois.StatusCode);
        await EsperarSemMensagemNovaAsync(host, 4);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Recuperar_LimitesSeparados_NaoSeImpedem(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var limites = host.Servicos.GetRequiredService<LimitesPedidos>();
        var c = await AcessosTests.PrepararAsync(host);
        var empresa = Guid.NewGuid();
        var primeiro = await CriarConfirmadoAsync(host);
        for (var i = 0; i < 3; i++)
        {
            using var ok = await RecuperarAsync(host, primeiro.Email);
            Assert.Equal(202, (int)ok.StatusCode);
        }

        Assert.True(limites.TentarEnvioAutenticado($"{empresa:N}:{primeiro.Email.ToUpperInvariant()}", out _));
        Assert.True(limites.TentarEnvioAutenticado($"utilizador:{primeiro.Id:N}", out _));
        using var acesso = await host.PedidoAsync(HttpMethod.Post, "/v1/seguranca/acessos", c.TokenAdministrador, c.Empresa.ToString(), HostApi.CorpoDarAcesso(primeiro.Email, c.PerfilConsulta.Id));
        Assert.Equal(201, (int)acesso.StatusCode);

        var segundo = await CriarConfirmadoAsync(host);
        for (var i = 0; i < 3; i++)
        {
            Assert.True(limites.TentarEnvioAutenticado($"{empresa:N}:{segundo.Email.ToUpperInvariant()}", out _));
            Assert.True(limites.TentarEnvioAutenticado($"utilizador:{segundo.Id:N}", out _));
        }

        using var resposta = await RecuperarAsync(host, segundo.Email);
        var mensagem = await EsperarAsync(host);
        while (mensagem.Destinatario != segundo.Email)
        {
            mensagem = await EsperarAsync(host);
        }

        Assert.Equal(202, (int)resposta.StatusCode);
        Assert.Equal("recuperacao", mensagem.Tipo);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Recuperacao_SemEnvio_Responde503(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await CriarConfirmadoAsync(host);

        using var recuperar = await RecuperarAsync(host, utilizador.Email);
        using var redefinir = await RedefinirAsync(host, utilizador.Id, "qualquer");

        Assert.Equal(503, (int)recuperar.StatusCode);
        Assert.Equal(503, (int)redefinir.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Recuperacao_Logs_SemTokenNemEmail(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, email: true);
        var utilizador = await CriarConfirmadoAsync(host);
        using var pedida = await RecuperarAsync(host, utilizador.Email);
        var (link, _, token) = LerLink(await EsperarAsync(host));
        using var redefinida = await RedefinirAsync(host, utilizador.Id, token);
        Assert.Equal(204, (int)redefinida.StatusCode);

        var proibidos = new[] { token, Uri.EscapeDataString(token), utilizador.Email, link };
        Assert.All(host.Logs.Registos, r =>
        {
            var texto = $"{r.Mensagem} {r.Excepcao}";
            Assert.All(proibidos, p => Assert.DoesNotContain(p, texto, StringComparison.Ordinal));
        });
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Redefinir_Recusada_NadaPorGravar(string sgbd)
    {
        var fim = new GravarNoFim();
        var rival = new AntesDeGravar();
        await using var host = await HostApi.CriarAsync(
            contentores,
            sgbd,
            s => s.AddSingleton<IStartupFilter>(fim).AddSingleton<IInterceptor>(rival),
            email: true);
        var (utilizador, token) = await PedirLinkAsync(host);
        await host.BloquearAsync(utilizador.Id);
        var bloqueado = (await host.LerUtilizadorAsync(utilizador.Id))!;

        async Task ExigirBloqueadaESemEventoAsync(string passo)
        {
            fim.ExigirSemFalha();
            var actual = (await host.LerUtilizadorAsync(utilizador.Id))!;
            Assert.True(
                actual.BloqueadoAte == bloqueado.BloqueadoAte && actual.TentativasFalhadas == bloqueado.TentativasFalhadas,
                $"{passo}: a conta deixou de estar bloqueada.");
            Assert.Empty(await host.LerRegistosAsync(r => r.Accao == "Seguranca.RecuperacaoConcluida" && r.AfectadoId == utilizador.Id));
        }

        using var alterado = await RedefinirAsync(host, utilizador.Id, (token[0] == 'A' ? 'B' : 'A') + token[1..]);
        Assert.Equal(400, (int)alterado.StatusCode);
        await ExigirBloqueadaESemEventoAsync("Token alterado");

        using var curta = await RedefinirAsync(host, utilizador.Id, token, "curta");
        Assert.Equal(400, (int)curta.StatusCode);
        await ExigirBloqueadaESemEventoAsync("Palavra-passe curta");

        rival.Armar<Utilizador>(EntityState.Modified, async _ =>
        {
            // Entre a leitura e a gravação, outro contexto muda a versão do utilizador.
            await using var ambito = host.Servicos.CreateAsyncScope();
            await ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>().Set<Utilizador>()
                .Where(u => u.Id == utilizador.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.Versao, u => u.Versao + 1), TestContext.Current.CancellationToken);
        });
        using var conflito = await RedefinirAsync(host, utilizador.Id, token);
        Assert.Equal(409, (int)conflito.StatusCode);
        await ExigirBloqueadaESemEventoAsync("Conflito de versão");

        using var valido = await RedefinirAsync(host, utilizador.Id, token);

        Assert.Equal(204, (int)valido.StatusCode);
        fim.ExigirSemFalha();
        Assert.Single(await host.LerRegistosAsync(r => r.Accao == "Seguranca.RecuperacaoConcluida" && r.AfectadoId == utilizador.Id));
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Redefinir_RepeticaoDepoisDoCommitFalhado_UmSoEvento(string sgbd)
    {
        var falha = new FalhaNoCommit();
        await using var host = await HostApi.CriarAsync(contentores, sgbd, s => s.AddSingleton<IInterceptor>(falha), repeticao: true, email: true);
        var (utilizador, token) = await PedirLinkAsync(host);
        var antes = (await host.LerRegistosAsync(r => r.EntidadeId == utilizador.Id)).Select(r => r.Id).ToHashSet();
        Exception transitoria = sgbd == ContentoresSgbd.PostgreSql
            ? new Npgsql.NpgsqlException("Falha simulada pelo teste.", new TimeoutException())
            : new TimeoutException("Falha simulada pelo teste.");

        // Armada só agora: as gravações da preparação também fazem commit.
        falha.Armar(transitoria);

        using var resposta = await RedefinirAsync(host, utilizador.Id, token);

        Assert.Equal(204, (int)resposta.StatusCode);
        // A falha rebentou mesmo, logo houve repetição.
        Assert.False(falha.Armada);
        Assert.Single(await host.LerRegistosAsync(r => r.Accao == "Seguranca.RecuperacaoConcluida" && r.AfectadoId == utilizador.Id));
        Assert.Single(await host.LerRegistosAsync(r => r.EntidadeId == utilizador.Id), r => !antes.Contains(r.Id));
    }
}
