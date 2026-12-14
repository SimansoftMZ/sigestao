using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

using Simansoft.SiGestao.Api.Contracts;
using Simansoft.SiGestao.Core.Empresas;
using Simansoft.SiGestao.Core.Identidade;
using Simansoft.SiGestao.Testing.Contentores;

namespace Simansoft.SiGestao.Api.Tests;

/// <summary>Host mínimo sobre o <see cref="TestServer"/>, com o <c>AddSiGestao</c> e o <c>MapSiGestao</c>, numa base partilhada por SGBD.</summary>
public sealed class HostApi : IAsyncDisposable
{
    /// <summary>Palavra-passe de teste (mais de 12 caracteres, sem regras de composição).</summary>
    public const string PalavraPasseDeTeste = "palavra-passe-de-teste";

    /// <summary>Palavra-passe que nunca é a de nenhum utilizador.</summary>
    public const string PalavraPasseErrada = "outra-palavra-errada";

    // Uma base por SGBD para todo o assembly, criada uma vez.
    private static readonly ConcurrentDictionary<string, Lazy<Task<string>>> Bases = new();

    private readonly WebApplication _aplicacao;

    private HostApi(WebApplication aplicacao, HttpClient cliente, RelogioAjustavel relogio, LogsCapturados logs, ContadorComandos comandos)
    {
        _aplicacao = aplicacao;
        Cliente = cliente;
        Relogio = relogio;
        Logs = logs;
        Comandos = comandos;
    }

    public HttpClient Cliente { get; }

    public RelogioAjustavel Relogio { get; }

    public LogsCapturados Logs { get; }

    public ContadorComandos Comandos { get; }

    public IServiceProvider Servicos => _aplicacao.Services;

    public static async Task<HostApi> CriarAsync(ContentoresSgbd contentores, string sgbd, Action<IServiceCollection>? configurar = null)
    {
        var ct = TestContext.Current.CancellationToken;
        var contentor = await contentores.ObterAsync(sgbd, ct);
        var cadeia = await Bases.GetOrAdd(sgbd, _ => new Lazy<Task<string>>(() => CriarBaseAsync(contentor))).Value;
        var relogio = new RelogioAjustavel();
        var logs = new LogsCapturados();
        var comandos = new ContadorComandos();

        var construtor = WebApplication.CreateSlimBuilder();
        construtor.WebHost.UseTestServer();
        construtor.Logging.ClearProviders();
        construtor.Logging.SetMinimumLevel(LogLevel.Trace);
        construtor.Services.AddSingleton<ILoggerProvider>(logs);
        construtor.Services.AddScoped<EmpresaActual>();
        construtor.Services.AddDbContext<ContextoApiTeste>(o => contentor.Configurar(o, cadeia).AddInterceptors(comandos));
        construtor.Services.AddPermissoes(new Permissao("Teste.Ler", "Ler os dados de teste"));
        construtor.Services.AddSingleton<TimeProvider>(relogio);
        construtor.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        construtor.Services.AddSiGestao<ContextoApiTeste>();

        // Esquema à parte (não é o esquema por omissão), para provar políticas que o usam.
        construtor.Services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, EsquemaTeste>(EsquemaTeste.Nome, null);

        configurar?.Invoke(construtor.Services);

        var aplicacao = construtor.Build();
        aplicacao.UseSiGestao();
        var v1 = aplicacao.MapSiGestao();

        // Endpoints de prova das exigências (interpretação 7 do plano).
        v1.MapGet("/teste/autenticado", () => "ok");
        v1.MapGet("/teste/empresa", (EmpresaActual empresa) => empresa.Id.ToString()).ExigeEmpresa();
        v1.MapGet("/teste/permissao", () => "ok").ExigePermissao("Teste.Ler");
        v1.MapGet("/teste/instalacao", () => "ok").ExigeAdministradorInstalacao();
        v1.MapGet("/teste/outro-esquema", () => "ok")
            .RequireAuthorization(p => p.AddAuthenticationSchemes(EsquemaTeste.Nome).RequireAuthenticatedUser())
            .ExigePermissao("Teste.Ler");
        v1.MapGet("/teste/anonimo-com-exigencia", () => "ok").AllowAnonymous().ExigePermissao("Teste.Ler");
        v1.MapGet("/teste/politica-recusada", () => "ok").RequireAuthorization(p => p.RequireAssertion(_ => false));
        aplicacao.MapGet("/teste-fora", () => "ok").ExigeEmpresa();

        await aplicacao.StartAsync(ct);
        return new HostApi(aplicacao, aplicacao.GetTestClient(), relogio, logs, comandos);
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

    /// <summary>Cria um utilizador com email único, pelo <see cref="UserManager{TUser}"/>; sem palavra-passe indicada usa a <see cref="PalavraPasseDeTeste"/>.</summary>
    public async Task<Utilizador> CriarUtilizadorAsync(string? palavraPasse = null, bool administradorInstalacao = false)
    {
        var utilizador = NovoUtilizador(administradorInstalacao);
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

    /// <summary>Chama <c>entrar</c>; <paramref name="email"/> ou <paramref name="palavraPasse"/> podem ser nulos para testar a validação.</summary>
    public Task<HttpResponseMessage> EntrarAsync(string? email, string? palavraPasse) =>
        Cliente.PostAsync(
            "/v1/seguranca/autenticacao/entrar",
            JsonContent.Create(new PedidoEntrar(email!, palavraPasse!), SiGestaoJsonContext.Default.PedidoEntrar),
            TestContext.Current.CancellationToken);

    /// <summary>Chama <c>renovar</c>.</summary>
    public Task<HttpResponseMessage> RenovarAsync(string? tokenRenovacao) =>
        Cliente.PostAsync(
            "/v1/seguranca/autenticacao/renovar",
            JsonContent.Create(new PedidoRenovar(tokenRenovacao!), SiGestaoJsonContext.Default.PedidoRenovar),
            TestContext.Current.CancellationToken);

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
            await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
            await GestorAcessos.CriarPerfilAdministradorAsync(contexto, administradorId, ct);
            await transaccao.CommitAsync(ct);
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
        await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
        await GestorAcessos.DarAcessoAsync(contexto, autorId, utilizadorId, perfil.Id, ct);
        await transaccao.CommitAsync(ct);
        return perfil;
    }

    /// <summary>Liga o <c>MudarPalavraPasse</c> directo na base, sem mexer no carimbo.</summary>
    public async Task LigarMudarPalavraPasseAsync(Guid id)
    {
        await using var ambito = Servicos.CreateAsyncScope();
        await ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>().Set<Utilizador>()
            .Where(u => u.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.MudarPalavraPasse, true), TestContext.Current.CancellationToken);
    }

    /// <summary>Grava o hash da palavra-passe de teste no formato antigo do Identity (V2), que o hasher actual aceita mas manda refazer.</summary>
    public async Task GravarHashAntigoAsync(Guid id)
    {
        var hash = new PasswordHasher<Utilizador>(Options.Create(new PasswordHasherOptions { CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV2 }))
            .HashPassword(NovoUtilizador(), PalavraPasseDeTeste);
        await using var ambito = Servicos.CreateAsyncScope();
        await ambito.ServiceProvider.GetRequiredService<ContextoApiTeste>().Set<Utilizador>()
            .Where(u => u.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.HashPalavraPasse, hash), TestContext.Current.CancellationToken);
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
        await using var transaccao = await contexto.Database.BeginTransactionAsync(ct);
        await GestorAcessos.AlterarUtilizadorAsync(contexto, id, actual.Versao, actual.Nome, false, actual.AdministradorInstalacao, ct);
        await transaccao.CommitAsync(ct);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Cliente.Dispose();
        await _aplicacao.DisposeAsync();
    }

    private static Utilizador NovoUtilizador(bool administradorInstalacao = false) =>
        new("Utilizador de teste", $"{Guid.NewGuid():N}@exemplo.test", administradorInstalacao);

    private static async Task<string> CriarBaseAsync(ContentorSgbd contentor)
    {
        var cadeia = contentor.NovaBase();
        var opcoes = contentor.Configurar(new DbContextOptionsBuilder<ContextoApiTeste>(), cadeia);
        await using var contexto = new ContextoApiTeste(opcoes.Options, new EmpresaActual());
        await contexto.Database.EnsureCreatedAsync(CancellationToken.None);
        return cadeia;
    }
}
