using System.Data.Common;
using System.Net;

using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using Simansoft.SiGestao.Api.Limites;
using Simansoft.SiGestao.Testing.Contentores;
using Simansoft.SiGestao.Testing.Passkeys;

namespace Simansoft.SiGestao.Api.Tests.Limites;

public class FalhasEntradaTests(ContentoresSgbd contentores)
{
    public enum Tentativa
    {
        Certa,
        Errada,
    }

    public enum Erro
    {
        Excepcao,
        Cancelamento,
    }

    public enum Captcha
    {
        Aceita,
        Recusa,
    }

    private const string Ip = "203.0.113.50";

    public static IEnumerable<TheoryDataRow<string, Tentativa>> CasosTentativa => Sgbds.Com(Tentativa.Certa, Tentativa.Errada);

    public static IEnumerable<TheoryDataRow<string, Erro>> CasosErro => Sgbds.Com(Erro.Excepcao, Erro.Cancelamento);

    public static IEnumerable<TheoryDataRow<string, Captcha>> CasosCaptcha => Sgbds.Com(Captcha.Aceita, Captcha.Recusa);

    private static string EmailNovo() => $"{Guid.NewGuid():N}@exemplo.test";

    // Falhas com emails que não existem: cada uma responde 401 e conta para o limite.
    private static async Task FalharAsync(HostApi host, int vezes, List<string>? emails = null)
    {
        for (var i = 0; i < vezes; i++)
        {
            var email = EmailNovo();
            emails?.Add(email);
            using var resposta = await host.EntrarAsync(email, HostApi.PalavraPasseErrada, Ip);
            Assert.Equal(401, (int)resposta.StatusCode);
        }
    }

    // Põe falhas directamente no contador do host, sem passar por pedidos.
    private static void PorFalhas(HostApi host, int vezes)
    {
        var contador = host.Servicos.GetRequiredService<LimitesPedidos>().FalhasEntrada;
        for (var i = 0; i < vezes; i++)
        {
            contador.Reservar(ChaveIp.De(IPAddress.Parse(Ip)), out _)!.Contar();
        }
    }

    private static async Task<bool> FalhouAsync(Task<HttpResponseMessage> pedido)
    {
        try
        {
            using var resposta = await pedido;
            return (int)resposta.StatusCode >= 500;
        }
        catch (Exception)
        {
            return true;
        }
    }

    [Theory]
    [MemberData(nameof(CasosTentativa))]
    public async Task Entrar_20Falhas_21aResponde429SemVerificar(string sgbd, Tentativa tentativa)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await FalharAsync(host, 20);
        host.Comandos.Zerar();

        using var resposta = await host.EntrarAsync(utilizador.Email, tentativa == Tentativa.Certa ? HostApi.PalavraPasseDeTeste : HostApi.PalavraPasseErrada, Ip);

        Assert.Equal(429, (int)resposta.StatusCode);
        Assert.InRange(resposta.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 3590, 3600);
        Assert.Equal(0, host.Comandos.Total);
        Assert.Equal(0, (await host.LerUtilizadorAsync(utilizador.Id))!.TentativasFalhadas);
        using var outroIp = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseDeTeste, "203.0.113.51");
        Assert.Equal(200, (int)outroIp.StatusCode);
    }

    // Falhas na entrada com chave de acesso: credencial e estado inválidos, que respondem 401 e contam.
    private static async Task FalharChaveAcessoAsync(HostApi host, int vezes)
    {
        for (var i = 0; i < vezes; i++)
        {
            using var resposta = await host.EntrarChaveAcessoAsync("{}", "estado-invalido", Ip);
            Assert.Equal(401, (int)resposta.StatusCode);
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarChaveAcesso_20Falhas_21aResponde429SemVerificar(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, configuracao: HostApi.ConfiguracaoFormasEntrada);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        using var autenticador = new AutenticadorPasskeyFalso("https://app.exemplo.co.mz") { Contador = 5 };
        using (var registo = await host.RegistarChaveAcessoAsync(acesso, autenticador, "Chave"))
        {
            Assert.Equal(201, (int)registo.StatusCode);
        }

        var (opcoes, estado) = await host.ObterOpcoesEntradaChaveAcessoAsync(Ip);
        autenticador.Contador = 6;
        var assercao = autenticador.CriarAssercao(opcoes);
        await FalharChaveAcessoAsync(host, 20);
        host.Comandos.Zerar();

        using var resposta = await host.EntrarChaveAcessoAsync(assercao, estado, Ip);

        Assert.Equal(429, (int)resposta.StatusCode);
        Assert.InRange(resposta.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 3590, 3600);
        Assert.Equal(0, host.Comandos.Total);
        Assert.Equal(5, Assert.Single(await host.LerChavesAcessoAsync(utilizador.Id)).Contador);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarChaveAcesso_PartilhaFalhasComPalavraPasse(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, configuracao: HostApi.ConfiguracaoFormasEntrada);
        await FalharAsync(host, 10);
        await FalharChaveAcessoAsync(host, 10);

        using var chave = await host.EntrarChaveAcessoAsync("{}", "estado-invalido", Ip);
        using var palavraPasse = await host.EntrarAsync(EmailNovo(), HostApi.PalavraPasseErrada, Ip);

        Assert.Equal(429, (int)chave.StatusCode);
        Assert.Equal(429, (int)palavraPasse.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarChaveAcesso_SucessoNaoConta(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, configuracao: HostApi.ConfiguracaoFormasEntrada);
        var utilizador = await host.CriarUtilizadorAsync();
        var (acesso, _) = await host.ObterTokensAsync(utilizador);
        using var autenticador = new AutenticadorPasskeyFalso("https://app.exemplo.co.mz");
        using (var registo = await host.RegistarChaveAcessoAsync(acesso, autenticador, "Chave"))
        {
            Assert.Equal(201, (int)registo.StatusCode);
        }

        for (var i = 1; i <= 21; i++)
        {
            autenticador.Contador = i;
            using var entrou = await host.EntrarChaveAcessoAsync(autenticador, Ip);
            Assert.Equal(200, (int)entrou.StatusCode);
        }
    }

    // Falhas na entrada externa: token e nonce inválidos, que respondem 401 e contam.
    private static async Task FalharExternoAsync(HostApi host, int vezes)
    {
        for (var i = 0; i < vezes; i++)
        {
            using var resposta = await host.EntrarExternoAsync("Google", "token-invalido", "nonce-invalido", Ip);
            Assert.Equal(401, (int)resposta.StatusCode);
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_20Falhas_21aResponde429SemVerificar(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, configuracao: HostApi.ConfiguracaoFormasEntrada);
        var utilizador = await host.CriarUtilizadorAsync();
        var sub = Guid.NewGuid().ToString("N");
        await host.GravarLoginExternoAsync(utilizador.Id, "Google", chave: sub);
        var nonce = await host.NonceAsync();
        var token = host.TokenOidc("Google", nonce, sub);
        await FalharExternoAsync(host, 20);
        host.Comandos.Zerar();

        using var resposta = await host.EntrarExternoAsync("Google", token, nonce, Ip);

        Assert.Equal(429, (int)resposta.StatusCode);
        Assert.InRange(resposta.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 3590, 3600);
        Assert.Equal(0, host.Comandos.Total);
        Assert.Null(Assert.Single(await host.LerLoginsExternosAsync(utilizador.Id)).UltimaUtilizacaoEm);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task EntrarExterno_SucessoNaoConta(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd, configuracao: HostApi.ConfiguracaoFormasEntrada);
        var utilizador = await host.CriarUtilizadorAsync();
        var sub = Guid.NewGuid().ToString("N");
        await host.GravarLoginExternoAsync(utilizador.Id, "Google", chave: sub);

        for (var i = 0; i < 21; i++)
        {
            var nonce = await host.NonceAsync();
            using var entrou = await host.EntrarExternoAsync("Google", host.TokenOidc("Google", nonce, sub), nonce, Ip);
            Assert.Equal(200, (int)entrou.StatusCode);
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_SucessosNaoContam(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();

        for (var i = 0; i < 25; i++)
        {
            using var certa = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseDeTeste, Ip);
            Assert.Equal(200, (int)certa.StatusCode);
        }

        await FalharAsync(host, 20);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_19FalhasE60EmSimultaneo_VerificaUma(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        PorFalhas(host, 19);

        var respostas = await Task.WhenAll(Enumerable.Range(0, 60).Select(async _ =>
        {
            using var resposta = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseErrada, Ip);
            return (int)resposta.StatusCode;
        }));

        Assert.Equal(1, respostas.Count(e => e == 401));
        Assert.Equal(59, respostas.Count(e => e == 429));
    }

    [Theory]
    [MemberData(nameof(CasosErro))]
    public async Task Entrar_ErroDuranteAVerificacao_DevolveOLugar(string sgbd, Erro erro)
    {
        var falha = new FalhaUmaVez();
        await using var host = await HostApi.CriarAsync(contentores, sgbd, s => s.AddSingleton<IInterceptor>(falha));
        var utilizador = await host.CriarUtilizadorAsync();
        PorFalhas(host, 19);
        falha.Armar(erro == Erro.Excepcao ? new InvalidOperationException("Falha simulada pelo teste.") : new OperationCanceledException());

        Assert.True(await FalhouAsync(host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseDeTeste, Ip)));

        using var seguinte = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseDeTeste, Ip);
        Assert.Equal(200, (int)seguinte.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_UmaHoraDepois_LibertaAsFalhas(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var utilizador = await host.CriarUtilizadorAsync();
        await FalharAsync(host, 20);
        host.Relogio.Agora = host.Relogio.Agora.AddHours(1).AddSeconds(1);

        using var resposta = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseDeTeste, Ip);

        Assert.Equal(200, (int)resposta.StatusCode);
    }

    [Theory]
    [MemberData(nameof(CasosCaptcha))]
    public async Task Entrar_ComFiltroCaptcha_PassaPeloFiltro(string sgbd, Captcha captcha)
    {
        var filtro = new FiltroCaptchaTeste(captcha == Captcha.Aceita);
        await using var host = await HostApi.CriarAsync(contentores, sgbd, s => s.AddSingleton<IFiltroCaptcha>(filtro));
        var utilizador = await host.CriarUtilizadorAsync();
        host.Comandos.Zerar();

        using var resposta = await host.EntrarAsync(utilizador.Email, HostApi.PalavraPasseDeTeste, Ip);

        Assert.Equal(1, filtro.Chamadas);
        if (captcha == Captcha.Aceita)
        {
            Assert.Equal(200, (int)resposta.StatusCode);
        }
        else
        {
            await HostApi.ConferirProblemaAsync(resposta, 400, FiltroCaptchaTeste.Recusa);
            Assert.Equal(0, host.Comandos.Total);
        }
    }

    [Theory]
    [MemberData(nameof(Sgbds.Todos), MemberType = typeof(Sgbds))]
    public async Task Entrar_LimiteAtingido_RegistaAChaveSemEmail(string sgbd)
    {
        await using var host = await HostApi.CriarAsync(contentores, sgbd);
        var emails = new List<string>();

        await FalharAsync(host, 20, emails);

        var avisos = host.Logs.Registos.Select(r => r.Mensagem).Where(m => m.Contains("falhas-entrada", StringComparison.Ordinal)).ToList();
        var aviso = Assert.Single(avisos);
        Assert.Contains(Ip, aviso, StringComparison.Ordinal);
        Assert.All(host.Logs.Registos, r => Assert.DoesNotContain(emails, e => r.Mensagem.Contains(e, StringComparison.OrdinalIgnoreCase)));
    }

    private sealed class FiltroCaptchaTeste(bool aceita) : IFiltroCaptcha
    {
        public const string Recusa = "Captcha recusado pelo teste.";

        private int _chamadas;

        public int Chamadas => Volatile.Read(ref _chamadas);

        public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext contexto, EndpointFilterDelegate seguinte)
        {
            Interlocked.Increment(ref _chamadas);
            return aceita
                ? seguinte(contexto)
                : ValueTask.FromResult<object?>(TypedResults.Problem(Recusa, statusCode: StatusCodes.Status400BadRequest));
        }
    }

    // Lança a excepção armada no primeiro comando à base e desarma-se.
    private sealed class FalhaUmaVez : DbCommandInterceptor
    {
        private Exception? _excepcao;

        public void Armar(Exception excepcao) => Volatile.Write(ref _excepcao, excepcao);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Lancar();
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Lancar();
            return base.ReaderExecuting(command, eventData, result);
        }

        private void Lancar()
        {
            if (Interlocked.Exchange(ref _excepcao, null) is { } e)
            {
                throw e;
            }
        }
    }
}
