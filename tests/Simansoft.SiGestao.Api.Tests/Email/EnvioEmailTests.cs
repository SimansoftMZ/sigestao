using System.Net;
using System.Text.Json;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging;

using Simansoft.SiGestao.Api.Email;

namespace Simansoft.SiGestao.Api.Tests.Email;

public class EnvioEmailTests
{
    private const string Endereco = "ana@exemplo.co.mz";

    private static readonly MensagemEmail Mensagem = new("confirmacao-email", Endereco, "Assunto", "Texto", "<p>Html</p>");

    public static TheoryData<string, string> ConfiguracoesInvalidas => new()
    {
        { "SemRemetente", "Email:Remetente:Endereco" },
        { "SemUrlCliente", "Email:UrlCliente" },
        { "PortaInvalida", "Email:Smtp:Porta" },
        { "PortaZero", "Email:Smtp:Porta" },
        { "PortaAcimaDoLimite", "Email:Smtp:Porta" },
        { "SegurancaDesconhecida", "Email:Smtp:Seguranca" },
    };

    private static Dictionary<string, string?> ConfiguracaoValida() => new()
    {
        ["Email:Remetente:Endereco"] = "no-reply@exemplo.co.mz",
        ["Email:UrlCliente"] = "https://app.exemplo.co.mz",
    };

    // Host «sem base»: o contexto aponta para uma base fictícia e nunca é aberto.
    private static WebApplication Construir(Dictionary<string, string?> configuracao, LogsCapturados logs, Action<IServiceCollection>? servicos = null, Action<WebApplication>? abrir = null)
    {
        var construtor = WebApplication.CreateSlimBuilder();
        construtor.WebHost.UseTestServer();
        construtor.Configuration.AddInMemoryCollection(configuracao);
        construtor.Logging.AddProvider(logs);
        construtor.Services.AddDbContext<ContextoApiTeste>(o => o.UseNpgsql("Host=localhost;Database=sem_ligacao;Username=x;Password=x"));
        servicos?.Invoke(construtor.Services);
        construtor.Services.AddSiGestao<ContextoApiTeste>();
        var aplicacao = construtor.Build();
        aplicacao.MapPost("/teste/email", (FilaEmail fila) => fila.Enfileirar(Mensagem) ? Results.StatusCode(202) : Results.StatusCode(500))
            .AllowAnonymous()
            .ExigeEnvioEmail();
        abrir?.Invoke(aplicacao);
        return aplicacao;
    }

    private static Task<HttpResponseMessage> Enviar(WebApplication aplicacao, CancellationToken ct) =>
        aplicacao.GetTestClient().PostAsync(new Uri("/teste/email", UriKind.Relative), null, ct);

    [Fact]
    public async Task ExigeEnvioEmail_SemEnvioDisponivel_Responde503()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var aplicacao = Construir([], new LogsCapturados());
        await aplicacao.StartAsync(ct);

        using var resposta = await Enviar(aplicacao, ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(ct));
        Assert.Equal("O envio de email não está disponível nesta instalação.", json.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task ExigeEnvioEmail_ComEnviadorDeTesteSemSmtp_EntregaAMensagem()
    {
        var ct = TestContext.Current.CancellationToken;
        var enviador = new EnviadorEmailMemoria();
        await using var aplicacao = Construir(ConfiguracaoValida(), new LogsCapturados(), s => s.AddSingleton<IEnviadorEmail>(enviador));
        await aplicacao.StartAsync(ct);

        using var resposta = await Enviar(aplicacao, ct);
        var recebida = await enviador.EsperarAsync(ct).WaitAsync(TimeSpan.FromSeconds(10), ct);

        Assert.Equal(HttpStatusCode.Accepted, resposta.StatusCode);
        Assert.Equal(Mensagem, recebida);
    }

    [Theory]
    [MemberData(nameof(ConfiguracoesInvalidas))]
    public async Task Arrancar_ComEnvioEConfiguracaoEmFalta_NaoArranca(string cenario, string chave)
    {
        var configuracao = ConfiguracaoValida();
        configuracao["Email:Smtp:Servidor"] = "localhost";
        switch (cenario)
        {
            case "SemRemetente":
                configuracao.Remove("Email:Remetente:Endereco");
                break;
            case "SemUrlCliente":
                configuracao.Remove("Email:UrlCliente");
                break;
            case "PortaInvalida":
                configuracao["Email:Smtp:Porta"] = "abc";
                break;
            case "PortaZero":
                configuracao["Email:Smtp:Porta"] = "0";
                break;
            case "PortaAcimaDoLimite":
                configuracao["Email:Smtp:Porta"] = "65536";
                break;
            case "SegurancaDesconhecida":
                configuracao["Email:Smtp:Seguranca"] = "Tls13";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(cenario), cenario, "Cenário desconhecido.");
        }

        await using var aplicacao = Construir(configuracao, new LogsCapturados());

        var excepcao = await Assert.ThrowsAsync<InvalidOperationException>(() => aplicacao.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains(chave, excepcao.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExigeEnvioEmail_ComEnviadorQueBloqueia_RespondeNaMesma()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var aplicacao = Construir(ConfiguracaoValida(), new LogsCapturados(), s => s.AddSingleton<IEnviadorEmail, EnviadorQueBloqueia>());
        await aplicacao.StartAsync(ct);
        var inicio = TimeProvider.System.GetTimestamp();

        using var primeira = await Enviar(aplicacao, ct);
        using var segunda = await Enviar(aplicacao, ct);

        Assert.Equal(HttpStatusCode.Accepted, primeira.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, segunda.StatusCode);
        Assert.True(TimeProvider.System.GetElapsedTime(inicio) < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Enviar_EnviadorFalha_RegistaTipoSemEndereco()
    {
        var ct = TestContext.Current.CancellationToken;
        var logs = new LogsCapturados();
        await using var aplicacao = Construir(ConfiguracaoValida(), logs, s => s.AddSingleton<IEnviadorEmail, EnviadorQueFalha>());
        await aplicacao.StartAsync(ct);

        using var resposta = await Enviar(aplicacao, ct);
        Assert.Equal(HttpStatusCode.Accepted, resposta.StatusCode);
        var limite = TimeProvider.System.GetUtcNow().AddSeconds(10);
        while (!logs.Registos.Any(r => r.Mensagem.Contains(Mensagem.Tipo, StringComparison.Ordinal)) && TimeProvider.System.GetUtcNow() < limite)
        {
            await Task.Delay(50, ct);
        }

        Assert.Contains(logs.Registos, r => r.Mensagem.Contains(Mensagem.Tipo, StringComparison.Ordinal));
        Assert.All(logs.Registos, r =>
        {
            Assert.DoesNotContain(Endereco, r.Mensagem, StringComparison.Ordinal);
            Assert.Null(r.Excepcao);
        });
    }

    [Fact]
    public void AddSiGestao_ComEmailSmtpServidor_RegistaEnviadorEmailSmtp()
    {
        var configuracao = ConfiguracaoValida();
        configuracao["Email:Smtp:Servidor"] = "localhost";
        IServiceProvider Montar(bool distro)
        {
            var servicos = new ServiceCollection();
            servicos.AddLogging();
            servicos.AddSingleton<Microsoft.Extensions.Hosting.IHostEnvironment>(new HostingEnvironment { ApplicationName = "Testes", ContentRootPath = AppContext.BaseDirectory });
            servicos.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(configuracao).Build());
            servicos.AddSiGestao<ContextoApiTeste>();
            if (distro)
            {
                servicos.AddSingleton<IEnviadorEmail, EnviadorEmailMemoria>();
            }

            return servicos.BuildServiceProvider();
        }

        Assert.IsType<EnviadorEmailSmtp>(Montar(false).GetRequiredService<IEnviadorEmail>());
        Assert.IsType<EnviadorEmailMemoria>(Montar(true).GetRequiredService<IEnviadorEmail>());
    }

    private static ServiceProvider MontarContentor(Dictionary<string, string?> configuracao, Action<IServiceCollection>? distro = null)
    {
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddSingleton<Microsoft.Extensions.Hosting.IHostEnvironment>(new HostingEnvironment { ApplicationName = "Testes", ContentRootPath = AppContext.BaseDirectory });
        servicos.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(configuracao).Build());
        servicos.AddSiGestao<ContextoApiTeste>();
        distro?.Invoke(servicos);
        return servicos.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    [Fact]
    public void FilaEmail_ComEnviadorScoped_ResolveSemLancarEFicaDisponivel()
    {
        using var contentor = MontarContentor(ConfiguracaoValida(), s => s.AddScoped<IEnviadorEmail, EnviadorEmailMemoria>());

        var excepcao = Record.Exception(() => contentor.GetRequiredService<FilaEmail>());

        Assert.Null(excepcao);
        Assert.True(contentor.GetRequiredService<FilaEmail>().Disponivel);
    }

    [Fact]
    public void GetServices_SemSmtpENemEnviadorDeDistro_NaoDevolveElementosNulos()
    {
        using var contentor = MontarContentor(ConfiguracaoValida());

        Assert.All(contentor.GetServices<IEnviadorEmail>(), e => Assert.NotNull(e));
        Assert.False(contentor.GetRequiredService<FilaEmail>().Disponivel);
    }

    [Fact]
    public void FilaEmail_ServidorSoComEspacos_FicaIndisponivel()
    {
        var configuracao = ConfiguracaoValida();
        configuracao["Email:Smtp:Servidor"] = "   ";
        using var contentor = MontarContentor(configuracao);

        Assert.False(contentor.GetRequiredService<FilaEmail>().Disponivel);
    }

    [Fact]
    public async Task Documento_ExigeEnvioEmail_Documenta503()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var aplicacao = Construir([], new LogsCapturados(), abrir: a => a.MapOpenApi());
        await aplicacao.StartAsync(ct);

        using var resposta = await aplicacao.GetTestClient().GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), ct);
        using var documento = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(ct));

        var r503 = documento.RootElement.GetProperty("paths").GetProperty("/teste/email").GetProperty("post").GetProperty("responses").GetProperty("503");
        Assert.True(r503.GetProperty("content").TryGetProperty("application/problem+json", out _));
    }

    [Fact]
    public async Task ExigeEnvioEmail_ConfiguracaoChegaDepoisDeAddSiGestao_NaoResponde503()
    {
        var ct = TestContext.Current.CancellationToken;
        var construtor = WebApplication.CreateSlimBuilder();
        construtor.WebHost.UseTestServer();
        construtor.Logging.AddProvider(new LogsCapturados());
        construtor.Services.AddDbContext<ContextoApiTeste>(o => o.UseNpgsql("Host=localhost;Database=sem_ligacao;Username=x;Password=x"));
        construtor.Services.AddSiGestao<ContextoApiTeste>();
        var configuracao = ConfiguracaoValida();
        configuracao["Email:Smtp:Servidor"] = "localhost";
        construtor.Configuration.AddInMemoryCollection(configuracao);
        await using var aplicacao = construtor.Build();
        aplicacao.MapPost("/teste/email", () => Results.StatusCode(202)).AllowAnonymous().ExigeEnvioEmail();
        await aplicacao.StartAsync(ct);

        using var resposta = await Enviar(aplicacao, ct);

        Assert.Equal(HttpStatusCode.Accepted, resposta.StatusCode);
    }

    [Fact]
    public void AddSiGestao_ConfiguracaoRegistadaPorFabricaQueExigeOutroServico_NaoLanca()
    {
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddSingleton<Microsoft.Extensions.Hosting.IHostEnvironment>(new HostingEnvironment { ApplicationName = "Testes", ContentRootPath = AppContext.BaseDirectory });
        servicos.AddSingleton<IConfiguration>(sp => sp.GetService<FonteDeConfiguracao>()!.Configuracao);

        var excepcao = Record.Exception(() => servicos.AddSiGestao<ContextoApiTeste>());

        Assert.Null(excepcao);
    }

    [Fact]
    public void ToString_ComPalavraPasse_NaoAExpoe()
    {
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Smtp:PalavraPasse"] = "segredo-smtp-123" }).Build();

        var texto = OpcoesEmail.Ler(configuracao).ToString();

        Assert.DoesNotContain("segredo-smtp-123", texto, StringComparison.Ordinal);
    }

    private sealed class FonteDeConfiguracao
    {
        public IConfiguration Configuracao { get; } = new ConfigurationBuilder().Build();
    }

    private sealed class EnviadorQueBloqueia : IEnviadorEmail
    {
        public Task EnviarAsync(MensagemEmail mensagem, CancellationToken ct) => Task.Delay(Timeout.Infinite, ct);
    }

    private sealed class EnviadorQueFalha : IEnviadorEmail
    {
        public Task EnviarAsync(MensagemEmail mensagem, CancellationToken ct) =>
            throw new InvalidOperationException($"Recusou o destinatário {mensagem.Destinatario}.");
    }
}
