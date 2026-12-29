using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Api.Email;
using Simansoft.SiGestao.Api.Externos;
using Simansoft.SiGestao.Api.Seguranca;
using Simansoft.SiGestao.Core.Auditoria;
using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;
using Simansoft.SiGestao.Testing.Externos;
using Simansoft.SiGestao.Testing.Passkeys;

namespace Simansoft.SiGestao.Api.Tests;

/// <summary>Host mínimo sobre o <see cref="TestServer"/>, com o <c>AddSiGestao</c> e o <c>MapSiGestao</c>, numa base partilhada por SGBD.</summary>
public sealed class HostApi : IAsyncDisposable
{
    /// <summary>Palavra-passe de teste (mais de 12 caracteres, sem regras de composição).</summary>
    public const string PalavraPasseDeTeste = "palavra-passe-de-teste";

    /// <summary>Palavra-passe que nunca é a de nenhum utilizador.</summary>
    public const string PalavraPasseErrada = "outra-palavra-errada";

    /// <summary>Segredo do Facebook da <see cref="ConfiguracaoFormasEntrada"/>; nunca pode sair do servidor.</summary>
    public const string SegredoFacebookDeTeste = "segredo-de-teste-nunca-sai";

    /// <summary>Client ID da Microsoft da <see cref="ConfiguracaoFormasEntrada"/>.</summary>
    public const string ClientIdMicrosoftDeTeste = "11111111-1111-1111-1111-111111111111";

    /// <summary>Inquilino da Microsoft da <see cref="ConfiguracaoFormasEntrada"/>.</summary>
    public const string InquilinoMicrosoftDeTeste = "22222222-2222-2222-2222-222222222222";

    /// <summary>Configuração de prova com todas as formas de entrar ligadas e todas as chaves válidas.</summary>
    public static IReadOnlyDictionary<string, string?> ConfiguracaoFormasEntrada { get; } = new Dictionary<string, string?>
    {
        ["Identidade:Passkeys:Dominio"] = "exemplo.co.mz",
        ["Identidade:Passkeys:Origens:0"] = "https://app.exemplo.co.mz",
        ["Identidade:Passkeys:Origens:1"] = "https://exemplo.co.mz:8443",
        ["Identidade:Passkeys:Origens:2"] = "android:apk-key-hash:abc_DEF-123",
        ["Identidade:Externos:Google:ClientIds:0"] = "google-web.apps.googleusercontent.com",
        ["Identidade:Externos:Google:ClientIds:1"] = "google-android.apps.googleusercontent.com",
        ["Identidade:Externos:Microsoft:ClientId"] = ClientIdMicrosoftDeTeste,
        ["Identidade:Externos:Microsoft:Inquilinos:0"] = InquilinoMicrosoftDeTeste,
        ["Identidade:Externos:Apple:ClientIds:0"] = "mz.co.exemplo.app",
        ["Identidade:Externos:Facebook:AppId"] = "1234567890",
        ["Identidade:Externos:Facebook:AppSecret"] = SegredoFacebookDeTeste,
    };

    // Uma base por SGBD para todo o assembly, criada uma vez.
    private static readonly ConcurrentDictionary<string, Lazy<Task<string>>> Bases = new();

    private readonly WebApplication _aplicacao;

    private HostApi(WebApplication aplicacao, HttpClient cliente, RelogioAjustavel relogio, LogsCapturados logs, ContadorComandos comandos, EnviadorEmailMemoria? email, EmissorOidcFalso emissor)
    {
        _aplicacao = aplicacao;
        Cliente = cliente;
        Relogio = relogio;
        Logs = logs;
        Comandos = comandos;
        Email = email;
        Emissor = emissor;
    }

    public HttpClient Cliente { get; }

    public RelogioAjustavel Relogio { get; }

    public LogsCapturados Logs { get; }

    public ContadorComandos Comandos { get; }

    /// <summary>Enviador em memória; só existe quando o host se criou com <c>email</c>.</summary>
    public EnviadorEmailMemoria? Email { get; }

    /// <summary>Emissor OIDC falso (relógio do sistema) ligado ao cliente HTTP <see cref="ValidadorTokensExternos.NomeCliente"/>: nenhum teste chega à rede.</summary>
    public EmissorOidcFalso Emissor { get; }

    public IServiceProvider Servicos => _aplicacao.Services;

    /// <summary>Cria o host.</summary>
    /// <param name="contentores">Contentores de SGBD do assembly.</param>
    /// <param name="sgbd">SGBD do teste.</param>
    /// <param name="configurar">Regista serviços a mais; os <see cref="IInterceptor"/> registados juntam-se às opções do contexto.</param>
    /// <param name="repeticao">Liga a repetição automática (<c>EnableRetryOnFailure</c>) no provedor, como numa distro de produção.</param>
    /// <param name="baseNova">Usa uma base só deste host, em vez da partilhada.</param>
    /// <param name="email">Liga o envio de email: junta o remetente e o <c>Email:UrlCliente</c> (<c>https://app.exemplo.test</c>) à configuração e regista um <see cref="EnviadorEmailMemoria"/>, exposto em <see cref="Email"/>.</param>
    /// <param name="configuracao">Chaves de configuração a juntar antes do <c>Build</c> (por exemplo <c>Identidade:AutoRegisto</c>); prevalecem sobre as do <paramref name="email"/>.</param>
    public static async Task<HostApi> CriarAsync(ContentoresSgbd contentores, string sgbd, Action<IServiceCollection>? configurar = null, bool repeticao = false, bool baseNova = false, bool email = false, IReadOnlyDictionary<string, string?>? configuracao = null)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = baseNova
            ? await CriarBaseAsync(contentor)
            : await Bases.GetOrAdd(sgbd, _ => new Lazy<Task<string>>(() => CriarBaseAsync(contentor))).Value;
        var relogio = new RelogioAjustavel();
        var logs = new LogsCapturados();
        var comandos = new ContadorComandos();

        var construtor = WebApplication.CreateSlimBuilder();
        construtor.WebHost.UseTestServer();
        construtor.Logging.ClearProviders();
        construtor.Logging.SetMinimumLevel(LogLevel.Trace);
        construtor.Services.AddSingleton<ILoggerProvider>(logs);
        EnviadorEmailMemoria? enviador = null;
        if (email)
        {
            enviador = new EnviadorEmailMemoria();
            construtor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Email:Remetente:Endereco"] = "no-reply@exemplo.test",
                ["Email:UrlCliente"] = "https://app.exemplo.test",
            });
            construtor.Services.AddSingleton<IEnviadorEmail>(enviador);
        }

        if (configuracao is not null)
        {
            construtor.Configuration.AddInMemoryCollection(configuracao);
        }

        construtor.Services.AddScoped<EmpresaActual>();
        construtor.Services.AddDbContext<ContextoApiTeste>((sp, o) =>
        {
            if (repeticao)
            {
                // A repetição automática liga-se no provedor; o kit de testes não a configura.
                if (sgbd == ContentoresSgbd.PostgreSql)
                {
                    o.UseNpgsql(cadeia, p => p.EnableRetryOnFailure());
                }
                else
                {
                    o.UseSqlServer(cadeia, p => p.EnableRetryOnFailure());
                }
            }
            else
            {
                contentor.Configurar(o, cadeia);
            }

            o.AddInterceptors(comandos).AddInterceptors(sp.GetServices<IInterceptor>());
        });
        construtor.Services.AddPermissoes(new Permissao("Teste.Ler", "Ler os dados de teste"));
        construtor.Services.AddSingleton<TimeProvider>(relogio);
        construtor.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        construtor.Services.AddSiGestao<ContextoApiTeste>();

        // Depois do AddSiGestao, para que o handler primário do emissor falso prevaleça.
        var emissor = new EmissorOidcFalso { SegredoFacebook = SegredoFacebookDeTeste };
        construtor.Services.AddHttpClient(ValidadorTokensExternos.NomeCliente).ConfigurePrimaryHttpMessageHandler(emissor.CriarHandler);

        // Esquema à parte (não é o esquema por omissão), para provar políticas que o usam.
        construtor.Services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, EsquemaTeste>(EsquemaTeste.Nome, null);

        configurar?.Invoke(construtor.Services);

        var aplicacao = construtor.Build();
        IpTeste.Usar(aplicacao);
        aplicacao.UseSiGestao();
        var v1 = aplicacao.MapSiGestao();

        // Endpoints de prova das exigências (interpretação 7 do plano).
        v1.MapGet("/teste/autenticado", () => "ok");
        v1.MapGet("/teste/publico", () => "ok").AllowAnonymous().RequireRateLimiting("publico");
        v1.MapGet("/teste/empresa", (EmpresaActual empresa) => empresa.Id.ToString()).ExigeEmpresa();
        v1.MapGet("/teste/permissao", () => "ok").ExigePermissao("Teste.Ler");
        v1.MapGet("/teste/instalacao", () => "ok").ExigeAdministradorInstalacao();
        v1.MapGet("/teste/outro-esquema", () => "ok")
            .RequireAuthorization(p => p.AddAuthenticationSchemes(EsquemaTeste.Nome).RequireAuthenticatedUser())
            .ExigePermissao("Teste.Ler");
        v1.MapGet("/teste/sessao-recente", () => "ok").ExigeSessaoRecente();
        v1.MapGet("/teste/forma-entrada", () => "ok").AllowAnonymous().ExigeFormaEntrada(FormaEntrada.ChaveAcesso);
        v1.MapGet("/teste/politica-recusada", () => "ok").RequireAuthorization(p => p.RequireAssertion(_ => false));
        aplicacao.MapGet("/teste-fora", () => "ok").ExigeEmpresa();

        await aplicacao.StartAsync(ct);
        return new HostApi(aplicacao, aplicacao.GetTestClient(), relogio, logs, comandos, enviador, emissor);
    }

    /// <summary>Lê o corpo da resposta como JSON.</summary>
    public static async Task<JsonDocument> LerAsync(HttpResponseMessage resposta) =>
        JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

    /// <summary>Confere o estado, o tipo <c>application/problem+json</c> e o <c>detail</c> exacto de uma recusa.</summary>
    public static async Task ConferirProblemaAsync(HttpResponseMessage resposta, int estado, string detalhe)
    {
        Assert.Equal(estado, (int)resposta.StatusCode);
        Assert.Equal("application/problem+json", resposta.Content.Headers.ContentType?.MediaType);
        using var documento = await LerAsync(resposta);
        Assert.Equal(detalhe, documento.RootElement.GetProperty("detail").GetString());
    }

    /// <summary>Cria um utilizador com email único, pelo <see cref="UserManager{TUser}"/>; sem palavra-passe indicada usa a <see cref="PalavraPasseDeTeste"/>, e sem nome «Utilizador de teste»; o <paramref name="email"/> dado prevalece sobre o único gerado.</summary>
    public async Task<Utilizador> CriarUtilizadorAsync(string? palavraPasse = null, bool administradorInstalacao = false, string? nome = null, string? email = null)
    {
        var utilizador = NovoUtilizador(administradorInstalacao, nome, email);
        await using var ambito = Servicos.CreateAsyncScope();
        var gestor = ambito.ServiceProvider.GetRequiredService<UserManager<Utilizador>>();
        var resultado = await gestor.CreateAsync(utilizador, palavraPasse ?? PalavraPasseDeTeste);
        Assert.True(resultado.Succeeded, string.Join(';', resultado.Errors.Select(e => e.Code)));
        return utilizador;
    }

    /// <summary>Grava um utilizador pelo contexto, sem palavra-passe.</summary>
    public async Task<Utilizador> GravarUtilizadorAsync()
    {
        var utilizador = NovoUtilizador();
        await using var ambito = Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        contexto.Add(utilizador);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return utilizador;
    }

    /// <summary>Chama <c>entrar</c>; <paramref name="email"/> ou <paramref name="palavraPasse"/> podem ser nulos para testar a validação. O <paramref name="ip"/> vai no <c>X-Ip-Teste</c>.</summary>
    public Task<HttpResponseMessage> EntrarAsync(string? email, string? palavraPasse, string? ip = null) =>
        PostarAsync(
            "/v1/seguranca/autenticacao/entrar",
            JsonContent.Create(new PedidoEntrar(email!, palavraPasse!), SiGestaoJsonContext.Default.PedidoEntrar),
            ip);

    /// <summary>Chama <c>renovar</c>. O <paramref name="ip"/> vai no <c>X-Ip-Teste</c>.</summary>
    public Task<HttpResponseMessage> RenovarAsync(string? tokenRenovacao, string? ip = null) =>
        PostarAsync(
            "/v1/seguranca/autenticacao/renovar",
            JsonContent.Create(new PedidoRenovar(tokenRenovacao!), SiGestaoJsonContext.Default.PedidoRenovar),
            ip);

    private Task<HttpResponseMessage> PostarAsync(string rota, HttpContent? corpo, string? ip)
    {
        var pedido = new HttpRequestMessage(HttpMethod.Post, rota) { Content = corpo };
        if (ip is not null)
        {
            pedido.Headers.Add(IpTeste.Cabecalho, ip);
        }

        return Cliente.SendAsync(pedido, TestContext.Current.CancellationToken);
    }

    /// <summary>Entra com a <see cref="PalavraPasseDeTeste"/> (ou a indicada) e devolve os tokens de acesso e de renovação.</summary>
    public async Task<(string Acesso, string Renovacao)> ObterTokensAsync(Utilizador utilizador, string? palavraPasse = null)
    {
        using var resposta = await EntrarAsync(utilizador.Email, palavraPasse ?? PalavraPasseDeTeste);
        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await LerAsync(resposta);
        return (corpo.RootElement.GetProperty("accessToken").GetString()!, corpo.RootElement.GetProperty("refreshToken").GetString()!);
    }

    /// <summary>Envia um pedido, com o token de acesso e o cabeçalho <c>X-Empresa</c> (um ou mais valores) quando indicados.</summary>
    public Task<HttpResponseMessage> PedidoAsync(HttpMethod metodo, string rota, string? tokenAcesso = null, StringValues empresa = default, HttpContent? corpo = null)
    {
        var pedido = new HttpRequestMessage(metodo, rota) { Content = corpo };
        if (tokenAcesso is not null)
        {
            pedido.Headers.Authorization = new("Bearer", tokenAcesso);
        }

        if (empresa.Count > 0)
        {
            pedido.Headers.TryAddWithoutValidation("X-Empresa", (IEnumerable<string>)empresa.ToArray()!);
        }

        return Cliente.SendAsync(pedido, TestContext.Current.CancellationToken);
    }

    /// <summary>Envia um GET com o cabeçalho <c>X-Empresa</c> vazio directo ao servidor: o <see cref="HttpClient"/> não envia cabeçalhos de valor vazio.</summary>
    public Task<HttpContext> PedidoComEmpresaVaziaAsync(string rota, string tokenAcesso) =>
        _aplicacao.GetTestServer().SendAsync(ctx =>
        {
            ctx.Request.Method = "GET";
            ctx.Request.Path = rota;
            ctx.Request.Headers.Authorization = "Bearer " + tokenAcesso;
            ctx.Request.Headers["X-Empresa"] = string.Empty;
        });

    /// <summary>Como <see cref="ConferirProblemaAsync(HttpResponseMessage, int, string)"/>, para a resposta de um <see cref="HttpContext"/>.</summary>
    public static async Task ConferirProblemaAsync(HttpContext contexto, int estado, string detalhe)
    {
        Assert.Equal(estado, contexto.Response.StatusCode);
        Assert.StartsWith("application/problem+json", contexto.Response.ContentType);
        using var leitor = new StreamReader(contexto.Response.Body);
        using var documento = JsonDocument.Parse(await leitor.ReadToEndAsync(TestContext.Current.CancellationToken));
        Assert.Equal(detalhe, documento.RootElement.GetProperty("detail").GetString());
    }

    /// <summary>Grava uma empresa <c>PT</c> (sem empresa activa) e cria o perfil Administrador e o acesso do utilizador, numa transacção.</summary>
    public async Task<Guid> CriarEmpresaAsync(Guid administradorId, string? nome = null)
    {
        var ct = TestContext.Current.CancellationToken;
        var empresa = new Empresa(nome ?? $"Empresa {Guid.NewGuid():N}", "PT", Guid.NewGuid().ToString("N")[..20].ToUpperInvariant(), "Africa/Maputo");
        await using (var ambito = Servicos.CreateAsyncScope())
        {
            var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
            contexto.Add(empresa);
            await contexto.SaveChangesAsync(ct);
        }

        await using (var ambito = Servicos.CreateAsyncScope())
        {
            ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresa.Id);
            var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
            await EmTransaccaoAsync(contexto, () => GestorAcessos.CriarPerfilAdministradorAsync(contexto, administradorId, ct), ct);
        }

        return empresa.Id;
    }

    /// <summary>Cria um perfil novo com as permissões indicadas e dá-o ao utilizador, pelo <see cref="GestorAcessos"/>.</summary>
    public async Task<Perfil> DarAcessoAsync(Guid empresaId, Guid autorId, Guid utilizadorId, params string[] permissoes)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var ambito = Servicos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresaId);
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        var perfil = new Perfil($"Perfil {Guid.NewGuid():N}", permissoes, ambito.ServiceProvider.GetRequiredService<CatalogoPermissoes>());
        contexto.Add(perfil);
        await contexto.SaveChangesAsync(ct);
        await EmTransaccaoAsync(contexto, () => GestorAcessos.DarAcessoAsync(contexto, autorId, utilizadorId, perfil.Id, ct), ct);
        return perfil;
    }

    // Dentro da estratégia de execução, para servir também os hosts com repetição automática.
    private static Task<T> EmTransaccaoAsync<T>(ContextoApiTeste contexto, Func<Task<T>> accao, CancellationToken ct) =>
        contexto.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
            var resultado = await accao();
            await transaccao.CommitAsync(ct);
            return resultado;
        });

    /// <summary>Lê a entidade com tracking num âmbito novo, altera-a e grava-a pelo <c>SaveChanges</c>. O <c>CurrentValue</c> escreve no campo de apoio, sem validar nem renovar o carimbo.</summary>
    public async Task AlterarNaBaseAsync<T>(Guid id, Action<EntityEntry<T>> alterar, Guid? empresa = null)
        where T : Entidade
    {
        var ct = TestContext.Current.CancellationToken;
        await using var ambito = Servicos.CreateAsyncScope();
        if (empresa is { } activa)
        {
            ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(activa);
        }

        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        alterar(contexto.Entry(await contexto.Set<T>().AsTracking().SingleAsync(e => e.Id == id, ct)));
        await contexto.SaveChangesAsync(ct);
    }

    /// <summary>Liga o <c>MudarPalavraPasse</c> directo na base, sem mexer no carimbo.</summary>
    public Task LigarMudarPalavraPasseAsync(Guid id) =>
        AlterarNaBaseAsync<Utilizador>(id, u => u.Property(x => x.MudarPalavraPasse).CurrentValue = true);

    /// <summary>Põe o hash da palavra-passe a nulo directo na base, sem mexer no carimbo: a conta fica sem palavra-passe e os tokens continuam válidos.</summary>
    public Task RetirarHashNaBaseAsync(Guid id) =>
        AlterarNaBaseAsync<Utilizador>(id, u => u.Property(x => x.HashPalavraPasse).CurrentValue = null);

    /// <summary>Grava uma chave de acesso do utilizador, com credencial única e o nome «Chave».</summary>
    public async Task<ChaveAcesso> GravarChaveAcessoAsync(Guid utilizadorId)
    {
        var chave = new ChaveAcesso(
            utilizadorId, Guid.NewGuid().ToByteArray(), [9, 9], 1, "usb", new byte[16], true, false, true, [1], [2], "Chave", Relogio.GetUtcNow().UtcDateTime);
        await using var ambito = Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        contexto.Add(chave);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return chave;
    }

    /// <summary>Lê as chaves de acesso do utilizador, por <c>CriadaEm</c> e <c>Id</c>, num contexto novo e sem tracking.</summary>
    public async Task<List<ChaveAcesso>> LerChavesAcessoAsync(Guid utilizadorId)
    {
        await using var ambito = Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        var chaves = await contexto.Set<ChaveAcesso>().AsNoTracking().Where(c => c.UtilizadorId == utilizadorId).ToListAsync(TestContext.Current.CancellationToken);
        return [.. chaves.OrderBy(c => c.CriadaEm).ThenBy(c => c.Id)];
    }

    /// <summary>Pede as opções de registo de chave de acesso; falha se não responder 200. Devolve o texto JSON das opções e o estado.</summary>
    public async Task<(string Opcoes, string Estado)> OpcoesChaveAcessoAsync(string acesso)
    {
        using var resposta = await PedidoAsync(HttpMethod.Post, "/v1/seguranca/eu/chaves-acesso/opcoes", acesso);
        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await LerAsync(resposta);
        return (corpo.RootElement.GetProperty("opcoes").GetRawText(), corpo.RootElement.GetProperty("estado").GetString()!);
    }

    /// <summary>Corpo de <c>POST /v1/seguranca/eu/chaves-acesso</c>; a credencial é o texto JSON do cliente e o nome pode ser nulo para testar a validação.</summary>
    public static JsonContent CorpoRegistarChaveAcesso(string credencialJson, string? estado, string? nome)
    {
        using var documento = JsonDocument.Parse(credencialJson);
        return JsonContent.Create(new PedidoRegistarChaveAcesso(documento.RootElement.Clone(), estado!, nome!), SiGestaoJsonContext.Default.PedidoRegistarChaveAcesso);
    }

    /// <summary>Corpo de <c>PUT /v1/seguranca/eu/chaves-acesso/{id}</c>; o nome pode ser nulo para testar a validação.</summary>
    public static JsonContent CorpoRenomearChaveAcesso(string? nome) =>
        JsonContent.Create(new PedidoRenomearChaveAcesso(nome!), SiGestaoJsonContext.Default.PedidoRenomearChaveAcesso);

    /// <summary>Envia o registo de uma chave de acesso com a credencial e o estado dados.</summary>
    public Task<HttpResponseMessage> RegistarChaveAcessoAsync(string acesso, string credencialJson, string? estado, string? nome) =>
        PedidoAsync(HttpMethod.Post, "/v1/seguranca/eu/chaves-acesso", acesso, corpo: CorpoRegistarChaveAcesso(credencialJson, estado, nome));

    /// <summary>Pede opções, cria a credencial com o <paramref name="autenticador"/> e envia o registo; devolve a resposta do registo.</summary>
    public async Task<HttpResponseMessage> RegistarChaveAcessoAsync(string acesso, AutenticadorPasskeyFalso autenticador, string nome)
    {
        var (opcoes, estado) = await OpcoesChaveAcessoAsync(acesso);
        return await RegistarChaveAcessoAsync(acesso, autenticador.CriarCredencial(opcoes), estado, nome);
    }

    /// <summary>Pede as opções de entrada com chave de acesso (anónimo). O <paramref name="ip"/> vai no <c>X-Ip-Teste</c>.</summary>
    public Task<HttpResponseMessage> OpcoesEntradaChaveAcessoAsync(string? ip = null) =>
        PostarAsync("/v1/seguranca/autenticacao/chave-acesso/opcoes", null, ip);

    /// <summary>Pede as opções de entrada; falha se não responder 200. Devolve o texto JSON das opções e o estado.</summary>
    public async Task<(string Opcoes, string Estado)> ObterOpcoesEntradaChaveAcessoAsync(string? ip = null)
    {
        using var resposta = await OpcoesEntradaChaveAcessoAsync(ip);
        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await LerAsync(resposta);
        return (corpo.RootElement.GetProperty("opcoes").GetRawText(), corpo.RootElement.GetProperty("estado").GetString()!);
    }

    /// <summary>Corpo de <c>POST /v1/seguranca/autenticacao/chave-acesso</c>; a credencial (texto JSON) ou o estado podem faltar para testar a validação.</summary>
    public static StringContent CorpoEntrarChaveAcesso(string? credencialJson, string? estado)
    {
        var corpo = new JsonObject();
        if (credencialJson is not null)
        {
            corpo["credencial"] = JsonNode.Parse(credencialJson);
        }

        if (estado is not null)
        {
            corpo["estado"] = estado;
        }

        return new StringContent(corpo.ToJsonString(), Encoding.UTF8, "application/json");
    }

    /// <summary>Envia a entrada com chave de acesso com a credencial e o estado dados. O <paramref name="ip"/> vai no <c>X-Ip-Teste</c>.</summary>
    public Task<HttpResponseMessage> EntrarChaveAcessoAsync(string? credencialJson, string? estado, string? ip = null) =>
        PostarAsync("/v1/seguranca/autenticacao/chave-acesso", CorpoEntrarChaveAcesso(credencialJson, estado), ip);

    /// <summary>Pede opções, cria a asserção com o <paramref name="autenticador"/> (já registado) e envia a entrada; devolve a resposta da entrada.</summary>
    public async Task<HttpResponseMessage> EntrarChaveAcessoAsync(AutenticadorPasskeyFalso autenticador, string? ip = null)
    {
        var (opcoes, estado) = await ObterOpcoesEntradaChaveAcessoAsync(ip);
        return await EntrarChaveAcessoAsync(autenticador.CriarAssercao(opcoes), estado, ip);
    }

    /// <summary>Pede um nonce externo (anónimo); falha se não responder 200. O <paramref name="ip"/> vai no <c>X-Ip-Teste</c>.</summary>
    public async Task<string> NonceAsync(string? ip = null)
    {
        using var resposta = await PostarAsync("/v1/seguranca/autenticacao/externo/nonce", null, ip);
        Assert.Equal(200, (int)resposta.StatusCode);
        using var corpo = await LerAsync(resposta);
        return corpo.RootElement.GetProperty("nonce").GetString()!;
    }

    /// <summary>
    /// ID token do <paramref name="fornecedor"/> (<c>Microsoft</c>, <c>Google</c> ou <c>Apple</c>; no <c>Facebook</c>, o token opaco do Graph, sem nonce) com o emissor e a audiência da <see cref="ConfiguracaoFormasEntrada"/>.
    /// A Microsoft leva <c>tid</c> (o <see cref="InquilinoMicrosoftDeTeste"/>) e <c>oid</c> (novo) se <paramref name="afirmacoes"/> não os trouxer, e o emissor segue o <c>tid</c>.
    /// </summary>
    public static string TokenOidc(EmissorOidcFalso emissor, string fornecedor, string nonce, string sub, string? email = null, IReadOnlyDictionary<string, object>? afirmacoes = null, DateTimeOffset? emitidoEm = null)
    {
        var claims = new Dictionary<string, object> { ["nonce"] = nonce };
        if (email is not null)
        {
            claims["email"] = email;
        }

        foreach (var (chave, valor) in afirmacoes ?? new Dictionary<string, object>())
        {
            claims[chave] = valor;
        }

        switch (fornecedor)
        {
            case "Google":
                return emissor.EmitirToken(EmissorOidcFalso.EmissorGoogle, "google-web.apps.googleusercontent.com", sub, claims, emitidoEm);
            case "Apple":
                return emissor.EmitirToken(EmissorOidcFalso.EmissorApple, "mz.co.exemplo.app", sub, claims, emitidoEm);
            case "Microsoft":
                claims.TryAdd("tid", InquilinoMicrosoftDeTeste);
                claims.TryAdd("oid", Guid.NewGuid().ToString("D"));
                return emissor.EmitirToken(EmissorOidcFalso.EmissorMicrosoft(Guid.Parse((string)claims["tid"])), ClientIdMicrosoftDeTeste, sub, claims, emitidoEm);
            case "Facebook":
                // Token opaco do Graph: o nonce não vai no token; o sub é o id do utilizador.
                return emissor.EmitirTokenFacebook(sub, email: email, emitidoEm: emitidoEm);
            case "FacebookLimitado":
                // ID token do Limited Login: JWT RS256 com a audiência igual ao AppId da app.
                return emissor.EmitirToken(EmissorOidcFalso.EmissorFacebookLimitado, "1234567890", sub, claims, emitidoEm);
            default:
                throw new ArgumentOutOfRangeException(nameof(fornecedor));
        }
    }

    /// <summary>Como <see cref="TokenOidc(EmissorOidcFalso, string, string, string, string?, IReadOnlyDictionary{string, object}?, DateTimeOffset?)"/>, com o <see cref="Emissor"/> do host.</summary>
    public string TokenOidc(string fornecedor, string nonce, string sub, string? email = null, IReadOnlyDictionary<string, object>? afirmacoes = null, DateTimeOffset? emitidoEm = null) =>
        TokenOidc(Emissor, fornecedor, nonce, sub, email, afirmacoes, emitidoEm);

    /// <summary>Grava um login externo do utilizador, com a <paramref name="chave"/> dada (ou uma única), e-mail «ana@exemplo.test» e, se pedido, já removido.</summary>
    public async Task<LoginExterno> GravarLoginExternoAsync(Guid utilizadorId, string fornecedor, bool removido = false, string? chave = null)
    {
        var agora = Relogio.GetUtcNow().UtcDateTime;
        var login = new LoginExterno(utilizadorId, fornecedor, chave ?? Guid.NewGuid().ToString("N"), "ana@exemplo.test", agora);
        if (removido)
        {
            login.Remover(agora.AddMinutes(1));
        }

        await using var ambito = Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        contexto.Add(login);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return login;
    }

    /// <summary>Corpo de <c>POST /v1/seguranca/eu/logins-externos</c>; os textos podem ser nulos para testar a validação.</summary>
    public static JsonContent CorpoAssociarLoginExterno(string? fornecedor, string? token, string? nonce) =>
        JsonContent.Create(new PedidoAssociarLoginExterno(fornecedor!, token!, nonce!), SiGestaoJsonContext.Default.PedidoAssociarLoginExterno);

    /// <summary>Envia a associação de um login externo com o fornecedor, o token e o nonce dados.</summary>
    public Task<HttpResponseMessage> AssociarLoginExternoAsync(string acesso, string? fornecedor, string? token, string? nonce) =>
        PedidoAsync(HttpMethod.Post, "/v1/seguranca/eu/logins-externos", acesso, corpo: CorpoAssociarLoginExterno(fornecedor, token, nonce));

    /// <summary>Corpo de <c>POST /v1/seguranca/autenticacao/externo</c>; os textos podem ser nulos para testar a validação.</summary>
    public static JsonContent CorpoEntrarExterno(string? fornecedor, string? token, string? nonce, string? nome = null) =>
        JsonContent.Create(new PedidoEntrarExterno(fornecedor!, token!, nonce!, nome), SiGestaoJsonContext.Default.PedidoEntrarExterno);

    /// <summary>Envia a entrada com um fornecedor externo (anónimo). O <paramref name="ip"/> vai no <c>X-Ip-Teste</c>.</summary>
    public Task<HttpResponseMessage> EntrarExternoAsync(string? fornecedor, string? token, string? nonce, string? ip = null, string? nome = null) =>
        PostarAsync("/v1/seguranca/autenticacao/externo", CorpoEntrarExterno(fornecedor, token, nonce, nome), ip);

    /// <summary>Lê os logins externos do utilizador (activos e removidos), por <c>CriadoEm</c> e <c>Id</c>, num contexto novo e sem tracking.</summary>
    public async Task<List<LoginExterno>> LerLoginsExternosAsync(Guid utilizadorId)
    {
        await using var ambito = Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        var logins = await contexto.Set<LoginExterno>().AsNoTracking().Where(l => l.UtilizadorId == utilizadorId).ToListAsync(TestContext.Current.CancellationToken);
        return [.. logins.OrderBy(l => l.CriadoEm).ThenBy(l => l.Id)];
    }

    /// <summary>Lê as linhas (de qualquer utilizador, activas ou removidas) com o par fornecedor e chave, num contexto novo e sem tracking.</summary>
    public async Task<List<LoginExterno>> LerLoginsExternosAsync(string fornecedor, string chave)
    {
        var bytes = Encoding.UTF8.GetBytes(chave);
        await using var ambito = Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        var logins = await contexto.Set<LoginExterno>().AsNoTracking().Where(l => l.Fornecedor == fornecedor).ToListAsync(TestContext.Current.CancellationToken);
        return [.. logins.Where(l => l.ChaveFornecedor.AsSpan().SequenceEqual(bytes))];
    }

    /// <summary>Marca o email como confirmado directo na base, sem mexer no carimbo.</summary>
    public Task ConfirmarEmailAsync(Guid id) =>
        AlterarNaBaseAsync<Utilizador>(id, u => u.Property(x => x.EmailConfirmado).CurrentValue = true);

    /// <summary>Grava o hash da palavra-passe de teste no formato antigo do Identity (V2), que o hasher actual aceita mas manda refazer.</summary>
    public async Task GravarHashAntigoAsync(Guid id)
    {
        var hash = new PasswordHasher<Utilizador>(Options.Create(new PasswordHasherOptions { CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV2 }))
            .HashPassword(NovoUtilizador(), PalavraPasseDeTeste);
        await AlterarNaBaseAsync<Utilizador>(id, u => u.Property(x => x.HashPalavraPasse).CurrentValue = hash);
    }

    /// <summary>Lê o utilizador num contexto novo, sem tracking; nulo se não existir.</summary>
    public async Task<Utilizador?> LerUtilizadorAsync(Guid id)
    {
        await using var ambito = Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        return await contexto.Set<Utilizador>().AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == id, TestContext.Current.CancellationToken);
    }

    /// <summary>Desactiva o utilizador pelo <see cref="GestorAcessos"/>, numa transacção.</summary>
    public async Task DesactivarAsync(Guid id)
    {
        var ct = TestContext.Current.CancellationToken;
        var actual = await LerUtilizadorAsync(id) ?? throw new InvalidOperationException("O utilizador não existe.");
        await using var ambito = Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        await EmTransaccaoAsync(contexto, () => GestorAcessos.AlterarUtilizadorAsync(contexto, id, actual.Versao, actual.Nome, false, actual.AdministradorInstalacao, ct), ct);
    }

    /// <summary>Cria um administrador da instalação e entra com ele.</summary>
    public async Task<(Utilizador Utilizador, string Acesso)> EntrarComoAdministradorAsync()
    {
        var utilizador = await CriarUtilizadorAsync(administradorInstalacao: true);
        var (acesso, _) = await ObterTokensAsync(utilizador);
        return (utilizador, acesso);
    }

    /// <summary>Número fiscal único para uma empresa <c>PT</c>, em minúsculas (a API grava-o em maiúsculas).</summary>
    public static string NovoNumeroFiscal() => Guid.NewGuid().ToString("N")[..20];

    /// <summary>Lê as empresas com o país e o número fiscal (já em maiúsculas), num contexto sem empresa activa.</summary>
    public async Task<List<Empresa>> LerEmpresasAsync(string pais, string numeroFiscal)
    {
        await using var ambito = Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        return await contexto.Set<Empresa>().AsNoTracking()
            .Where(e => e.Pais == pais && e.NumeroFiscal == numeroFiscal)
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Conta os utilizadores com o email (qualquer capitalização).</summary>
    public async Task<int> ContarUtilizadoresAsync(string email)
    {
        var normalizado = email.ToUpperInvariant();
        await using var ambito = Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        return await contexto.Set<Utilizador>().CountAsync(u => u.EmailNormalizado == normalizado, TestContext.Current.CancellationToken);
    }

    /// <summary>Bloqueia o utilizador por 15 minutos (pelo <see cref="Relogio"/>), com cinco tentativas falhadas, directo na base.</summary>
    public Task BloquearAsync(Guid id)
    {
        var fim = Relogio.GetUtcNow().UtcDateTime.AddMinutes(15);
        return AlterarNaBaseAsync<Utilizador>(id, u =>
        {
            u.Property(x => x.BloqueadoAte).CurrentValue = fim;
            u.Property(x => x.TentativasFalhadas).CurrentValue = 5;
        });
    }

    /// <summary>Corpo de <c>POST /v1/seguranca/empresas</c>; os textos podem ser nulos para testar a validação.</summary>
    public static JsonContent CorpoCriarEmpresa(string? nome, string? pais, string? numeroFiscal, string? fuso, Guid administradorId) =>
        JsonContent.Create(new PedidoCriarEmpresa(nome!, pais!, numeroFiscal!, fuso!, administradorId), SiGestaoJsonContext.Default.PedidoCriarEmpresa);

    /// <summary>Corpo de <c>POST /v1/seguranca/utilizadores</c>; os textos podem ser nulos para testar a validação.</summary>
    public static JsonContent CorpoCriarUtilizador(string? nome, string? email, string? palavraPasse, bool administradorInstalacao = false) =>
        JsonContent.Create(new PedidoCriarUtilizador(nome!, email!, palavraPasse!, administradorInstalacao), SiGestaoJsonContext.Default.PedidoCriarUtilizador);

    /// <summary>Corpo de <c>PUT /v1/seguranca/utilizadores/{id}</c>; o nome pode ser nulo para testar a validação.</summary>
    public static JsonContent CorpoAlterarUtilizador(string? nome, bool activo, bool administradorInstalacao, int versao) =>
        JsonContent.Create(new PedidoAlterarUtilizador(nome!, activo, administradorInstalacao, versao), SiGestaoJsonContext.Default.PedidoAlterarUtilizador);

    /// <summary>Corpo de <c>PUT /v1/seguranca/utilizadores/{id}/palavra-passe</c>; o texto pode ser nulo para testar a validação.</summary>
    public static JsonContent CorpoRedefinirPalavraPasse(string? palavraPasse) =>
        JsonContent.Create(new PedidoRedefinirPalavraPasse(palavraPasse!), SiGestaoJsonContext.Default.PedidoRedefinirPalavraPasse);

    /// <summary>Corpo de <c>PUT /v1/seguranca/empresas/actual</c>; os textos podem ser nulos para testar a validação.</summary>
    public static JsonContent CorpoAlterarEmpresa(string? nome, string? fuso, int versao) =>
        JsonContent.Create(new PedidoAlterarEmpresa(nome!, fuso!, versao), SiGestaoJsonContext.Default.PedidoAlterarEmpresa);

    /// <summary>Corpo de <c>POST /v1/seguranca/perfis</c>; o nome e a lista podem ser nulos para testar a validação.</summary>
    public static JsonContent CorpoCriarPerfil(string? nome, string[]? permissoes) =>
        JsonContent.Create(new PedidoCriarPerfil(nome!, permissoes!), SiGestaoJsonContext.Default.PedidoCriarPerfil);

    /// <summary>Corpo de <c>PUT /v1/seguranca/perfis/{id}</c>; o nome e a lista podem ser nulos para testar a validação.</summary>
    public static JsonContent CorpoAlterarPerfil(string? nome, string[]? permissoes, int versao) =>
        JsonContent.Create(new PedidoAlterarPerfil(nome!, permissoes!, versao), SiGestaoJsonContext.Default.PedidoAlterarPerfil);

    /// <summary>Lê os registos de auditoria que cumprem o filtro, de qualquer empresa, num contexto novo e sem tracking.</summary>
    public async Task<List<RegistoAuditoria>> LerRegistosAsync(Expression<Func<RegistoAuditoria, bool>> filtro)
    {
        await using var ambito = Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        return await contexto.Set<RegistoAuditoria>().IgnoreQueryFilters().AsNoTracking().Where(filtro).ToListAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Lê a empresa num contexto novo, sem tracking.</summary>
    public async Task<Empresa> LerEmpresaAsync(Guid id)
    {
        await using var ambito = Servicos.CreateAsyncScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        return await contexto.Set<Empresa>().AsNoTracking().SingleAsync(e => e.Id == id, TestContext.Current.CancellationToken);
    }

    /// <summary>Grava um perfil novo, sem acessos, com as permissões indicadas.</summary>
    public async Task<Perfil> CriarPerfilAsync(Guid empresaId, string nome, params string[] permissoes)
    {
        await using var ambito = Servicos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresaId);
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        var perfil = new Perfil(nome, permissoes, ambito.ServiceProvider.GetRequiredService<CatalogoPermissoes>());
        contexto.Add(perfil);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return perfil;
    }

    /// <summary>Lê os perfis da empresa, por nome, num contexto novo e sem tracking.</summary>
    public async Task<List<Perfil>> LerPerfisAsync(Guid empresaId)
    {
        await using var ambito = Servicos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresaId);
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        return await contexto.Set<Perfil>().AsNoTracking().OrderBy(p => p.Nome).ToListAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Lê os códigos das linhas de permissões do perfil, por ordem ordinal.</summary>
    public async Task<List<string>> LerPermissoesDoPerfilAsync(Guid empresaId, Guid perfilId)
    {
        await using var ambito = Servicos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresaId);
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        var codigos = await contexto.Set<PerfilPermissao>().AsNoTracking()
            .Where(p => p.PerfilId == perfilId)
            .Select(p => p.Permissao)
            .ToListAsync(TestContext.Current.CancellationToken);
        return [.. codigos.Order(StringComparer.Ordinal)];
    }

    /// <summary>Uma linha por perfil da empresa (id, nome, versão e permissões), para conferir que «nada muda».</summary>
    public async Task<List<string>> InstantaneoDosPerfisAsync(Guid empresaId)
    {
        var linhas = new List<string>();
        foreach (var perfil in await LerPerfisAsync(empresaId))
        {
            var permissoes = await LerPermissoesDoPerfilAsync(empresaId, perfil.Id);
            linhas.Add($"{perfil.Id}|{perfil.Nome}|{perfil.Versao}|{string.Join(',', permissoes)}");
        }

        return linhas;
    }

    /// <summary>Corpo de <c>POST /v1/seguranca/acessos</c>; o email pode ser nulo para testar a validação.</summary>
    public static JsonContent CorpoDarAcesso(string? email, Guid perfilId) =>
        JsonContent.Create(new PedidoDarAcesso(email!, perfilId), SiGestaoJsonContext.Default.PedidoDarAcesso);

    /// <summary>Corpo de <c>PUT /v1/seguranca/acessos/{id}</c>.</summary>
    public static JsonContent CorpoMudarAcesso(Guid perfilId, int versao) =>
        JsonContent.Create(new PedidoMudarAcesso(perfilId, versao), SiGestaoJsonContext.Default.PedidoMudarAcesso);

    /// <summary>Dá ao utilizador acesso à empresa com um perfil que já existe, pelo <see cref="GestorAcessos"/>.</summary>
    public async Task<Acesso> DarAcessoComPerfilAsync(Guid empresaId, Guid autorId, Guid utilizadorId, Guid perfilId)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var ambito = Servicos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresaId);
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        return await EmTransaccaoAsync(contexto, () => GestorAcessos.DarAcessoAsync(contexto, autorId, utilizadorId, perfilId, ct), ct);
    }

    /// <summary>Corpo de <c>POST /v1/seguranca/convites</c>; o email pode ser nulo para testar a validação.</summary>
    public static JsonContent CorpoConvidar(string? email, Guid perfilId) =>
        JsonContent.Create(new PedidoConvidar(email!, perfilId), SiGestaoJsonContext.Default.PedidoConvidar);

    /// <summary>Lê os convites da empresa, num contexto novo e sem tracking, por <c>Id</c>.</summary>
    public async Task<List<Convite>> LerConvitesAsync(Guid empresaId)
    {
        await using var ambito = Servicos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresaId);
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        var convites = await contexto.Set<Convite>().AsNoTracking().ToListAsync(TestContext.Current.CancellationToken);
        return [.. convites.OrderBy(c => c.Id)];
    }

    /// <summary>Lê o perfil Administrador da empresa, num contexto novo e sem tracking.</summary>
    public async Task<Perfil> PerfilAdministradorAsync(Guid empresaId) =>
        (await LerPerfisAsync(empresaId)).Single(p => p.Administrador);

    /// <summary>Lê os acessos da empresa, num contexto novo e sem tracking, por <c>Id</c>.</summary>
    public async Task<List<Acesso>> LerAcessosAsync(Guid empresaId)
    {
        await using var ambito = Servicos.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<EmpresaActual>().Definir(empresaId);
        var contexto = ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>();
        var acessos = await contexto.Set<Acesso>().AsNoTracking().ToListAsync(TestContext.Current.CancellationToken);
        return [.. acessos.OrderBy(a => a.Id)];
    }

    /// <summary>Lê o acesso do utilizador à empresa; falha se não existir.</summary>
    public async Task<Acesso> LerAcessoAsync(Guid empresaId, Guid utilizadorId) =>
        (await LerAcessosAsync(empresaId)).Single(a => a.UtilizadorId == utilizadorId);

    /// <summary>Uma linha por acesso da empresa (<c>id|utilizador|perfil|versao</c>), para conferir que «nada muda».</summary>
    public async Task<List<string>> InstantaneoDosAcessosAsync(Guid empresaId) =>
        [.. (await LerAcessosAsync(empresaId)).Select(a => $"{a.Id}|{a.UtilizadorId}|{a.PerfilId}|{a.Versao}")];

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Cliente.Dispose();
        await _aplicacao.DisposeAsync();
        Emissor.Dispose();
    }

    private static Utilizador NovoUtilizador(bool administradorInstalacao = false, string? nome = null, string? email = null) =>
        new(nome ?? "Utilizador de teste", email ?? $"{Guid.NewGuid():N}@exemplo.test", administradorInstalacao);

    private static async Task<string> CriarBaseAsync(ContentorSgbd contentor)
    {
        var cadeia = contentor.NovaBase();
        var opcoes = contentor.Configurar(new DbContextOptionsBuilder<ContextoApiTeste>(), cadeia);
        await using var contexto = new ContextoApiTeste(opcoes.Options, new EmpresaActual(), new ContextoAuditoria(TimeProvider.System));
        await contexto.Database.EnsureCreatedAsync(CancellationToken.None);
        return cadeia;
    }
}
